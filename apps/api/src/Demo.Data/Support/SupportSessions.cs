using System.Text.Json;
using Demo.Data.Audit;
using Demo.Platform.Audit;
using Demo.Platform.Support;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;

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
        await db.Database.ExecuteSqlAsync(
            $"""
            DECLARE @result int;
            EXEC @result = sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 15000;
            IF @result < 0 THROW 51000, 'The tenant''s support sessions stayed locked.', 1;
            """,
            cancellationToken);
        return await db.Tenants.AsNoTracking()
            .Where(tenant => tenant.Id == tenantId)
            .Select(tenant => tenant.Status)
            .SingleAsync(cancellationToken);
    }

    public SupportSession Start(Guid platformUserId, Guid tenantId, string reason)
    {
        var actor = AuditEntries.Require(audit, "Starting a support session");
        var session = db.SupportSessions.Add(SupportSession.Start(platformUserId, tenantId, reason, Now)).Entity;
        Record(session, actor, StartedAction, new { ExpiresAt = session.ExpiresAtUtc }, reason);
        return session;
    }

    /// <summary>Ends a session. When it had already reached a limit, the entry says so, and that the system ended it.</summary>
    public void End(SupportSession session, SupportSessionEnd how)
    {
        ArgumentNullException.ThrowIfNull(session);
        session.End(how, Now);
        var endedBy = session.EndedBy!.Value;
        var actor = endedBy is SupportSessionEnd.TimeLimit or SupportSessionEnd.Idle
            ? AuditContext.System("support-session-limits", audit.Current?.TraceId)
            : AuditEntries.Require(audit, "Ending a support session");
        Record(session, actor, EndedAction, new { EndedBy = Name(endedBy), StartedAt = session.StartedAtUtc, EndedAt = session.EndedAtUtc });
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

    private static string Name(SupportSessionEnd how) => how switch
    {
        SupportSessionEnd.Manual => "manual",
        SupportSessionEnd.TimeLimit => "time_limit",
        SupportSessionEnd.Idle => "idle",
        SupportSessionEnd.Revoked => "revoked",
        _ => throw new ArgumentOutOfRangeException(nameof(how), how, null),
    };
}
