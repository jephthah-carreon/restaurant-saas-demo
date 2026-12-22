using System.Buffers.Text;
using System.Data;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Demo.Data.Audit;
using Demo.Platform.Audit;
using Demo.Platform.Support;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Demo.Data.Support;

/// <summary>
/// Starts and ends support sessions, each with its entry in the tenant's audit chain (D1.2j, D1.2l). Nothing is saved
/// here: the row and its entry go in with the caller's next save. Runs on the platform or the jobs login, which see
/// every tenant's sessions.
/// </summary>
public sealed class SupportSessions(DemoDbContext db, AuditContextHolder audit, TimeProvider timeProvider)
{
    public const string StartedAction = "support.session_started";
    public const string EndedAction = "support.session_ended";
    public const string ChangesAllowedAction = "support.changes_allowed";

    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    /// <summary>Sessions whose end isn't written yet; some may be past a limit.</summary>
    public IQueryable<SupportSession> NotEnded => db.SupportSessions.Where(session => session.EndedAtUtc == null);

    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;

    /// <summary>The sessions of <see cref="NotEnded"/> that are within their limits now.</summary>
    public IQueryable<SupportSession> Open()
    {
        var now = Now;
        var idleSince = now - SupportSession.Idle;
        return NotEnded.Where(session => session.ExpiresAtUtc > now && session.LastSeenAtUtc > idleSince);
    }

    /// <summary>The sessions of <see cref="NotEnded"/> that have reached a limit.</summary>
    public IQueryable<SupportSession> PastLimit()
    {
        var now = Now;
        var idleSince = now - SupportSession.Idle;
        return NotEnded.Where(session => session.ExpiresAtUtc <= now || session.LastSeenAtUtc <= idleSince);
    }

    /// <summary>
    /// The tenant's status, read under a lock on the tenant's support sessions held until the transaction ends. Starting a
    /// session and ending a tenant's sessions both take it first, so one waits for the other and none is missed. It is
    /// an app lock of its own, taken before any audit-chain lock, so it can't deadlock with other audited saves.
    /// </summary>
    public async Task<TenantStatus> LockTenantAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var resource = $"support-tenant:{tenantId:N}";
        await using (var command = db.Database.GetDbConnection().CreateCommand())
        {
            command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction()
                ?? throw new InvalidOperationException("Locking a tenant's support sessions needs a transaction.");
            command.CommandText = "sp_getapplock";
            command.CommandType = CommandType.StoredProcedure;
            Add(command, "@Resource", resource);
            Add(command, "@LockMode", "Exclusive");
            Add(command, "@LockOwner", "Transaction");
            Add(command, "@LockTimeout", 15_000);
            var result = Add(command, "@Result", null);
            result.DbType = DbType.Int32;
            result.Direction = ParameterDirection.ReturnValue;
            await command.ExecuteNonQueryAsync(cancellationToken);
            if (result.Value is not int status || status < 0)
            {
                throw new TimeoutException($"The support sessions of tenant {tenantId} stayed locked.");
            }
        }

        return await db.Tenants.AsNoTracking()
            .Where(tenant => tenant.Id == tenantId)
            .Select(tenant => tenant.Status)
            .SingleAsync(cancellationToken);
    }

    private static DbParameter Add(DbCommand command, string name, object? value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value ?? DBNull.Value;
        command.Parameters.Add(parameter);
        return parameter;
    }

    public SupportSession Start(Guid platformUserId, Guid tenantId, string reason)
    {
        var actor = AuditEntries.Require(audit, "Starting a support session");
        var session = db.SupportSessions.Add(SupportSession.Start(platformUserId, tenantId, actor.ActorName, reason, Now)).Entity;
        Record(session, actor, StartedAction, new { ExpiresAt = session.ExpiresAtUtc }, reason);
        return session;
    }

    /// <summary>
    /// A new one-time code that opens <paramref name="session"/> on its tenant's host; only its hash is kept. Saved with the
    /// caller's next save.
    /// </summary>
    public string IssueHandoff(SupportSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var code = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        session.IssueHandoff(HashHandoff(code), Now);
        return code;
    }

    public static byte[] HashHandoff(string code) => SHA256.HashData(Encoding.UTF8.GetBytes(code));

    /// <summary>
    /// Lets <paramref name="session"/> make changes for the rest of its life, recorded once with <paramref name="reason"/>;
    /// <see langword="false"/> when they were already allowed, which changes nothing.
    /// </summary>
    public bool AllowChanges(SupportSession session, string reason)
    {
        ArgumentNullException.ThrowIfNull(session);
        var actor = AuditEntries.Require(audit, "Allowing a support session's changes");
        if (!session.AllowChanges(Now))
        {
            return false;
        }

        Record(session, actor, ChangesAllowedAction, new { AllowedAt = session.ChangesAllowedAtUtc }, reason);
        return true;
    }

    /// <summary>
    /// Ends a session and leaves the restaurant a notice of it. When it had already reached a limit, the entry says so, and
    /// that the system ended it.
    /// </summary>
    public void End(SupportSession session, SupportSessionEnd how)
    {
        ArgumentNullException.ThrowIfNull(session);
        session.End(how, Now);
        var endedBy = session.EndedBy!.Value;
        var actor = endedBy is SupportSessionEnd.TimeLimit or SupportSessionEnd.Idle
            ? AuditContext.System("support-session-limits", audit.Current?.TraceId)
            : AuditEntries.Require(audit, "Ending a support session");
        Record(session, actor, EndedAction, new
        {
            EndedBy = Name(endedBy),
            StartedAt = session.StartedAtUtc,
            EndedAt = session.EndedAtUtc,
            ChangesAllowed = session.ChangesAllowedAtUtc is not null,
        });
        db.TenantNotices.Add(TenantNotice.ForEnded(session, Now));
    }

    /// <summary>Ends every session of <paramref name="sessions"/>, a part of <see cref="NotEnded"/>.</summary>
    public async Task EndAllAsync(IQueryable<SupportSession> sessions, SupportSessionEnd how, CancellationToken cancellationToken)
    {
        foreach (var session in await sessions.ToListAsync(cancellationToken))
        {
            End(session, how);
        }
    }

    private void Record(SupportSession session, IAuditContext actor, string action, object details, string? reason = null)
    {
        var entry = AuditEntries.Create(
            actor,
            session.TenantId,
            Now,
            action,
            nameof(SupportSession),
            session.Id.ToString("D"),
            JsonSerializer.Serialize(details, _json),
            reason);
        entry.SupportSessionId = session.Id;
        db.AuditLog.Add(entry);
    }

    public static string Name(SupportSessionEnd how) => how switch
    {
        SupportSessionEnd.Manual => "manual",
        SupportSessionEnd.TimeLimit => "time_limit",
        SupportSessionEnd.Idle => "idle",
        SupportSessionEnd.Revoked => "revoked",
        _ => throw new ArgumentOutOfRangeException(nameof(how), how, null),
    };
}
