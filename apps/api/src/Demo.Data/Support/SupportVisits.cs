using System.Text.Json;
using Demo.Data.Audit;
using Demo.Platform.Audit;
using Demo.Platform.Support;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Demo.Data.Support;

/// <summary>A support session as the tenant's host sees it.</summary>
public sealed record SupportVisit(Guid Id, Guid PlatformUserId, string AdminName, DateTime LastSeenAtUtc, DateTime ExpiresAtUtc, bool ChangesAllowed);

/// <summary>
/// Support sessions on the tenant's own host (D1.2k), on the tenant login: row-level security shows only this tenant's
/// sessions, and the login may change only a session's handoff code and when it was last seen.
/// </summary>
public sealed class SupportVisits(DemoDbContext db, ITenantContext tenant, AuditContextHolder audit, TimeProvider timeProvider)
{
    public const string WriteRefusedAction = "support.write_refused";

    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;

    /// <summary>
    /// The open session this one-time code belongs to, with the code used up; <see langword="null"/> for an unknown,
    /// expired or used code, or one whose session has ended or reached a limit.
    /// </summary>
    public async Task<SupportVisit?> ExchangeAsync(string code, CancellationToken cancellationToken)
    {
        var hash = SupportSessions.HashHandoff(code);
        var now = Now;
        var visit = await Live(now)
            .Where(session => session.HandoffCodeHash == hash && session.HandoffExpiresAtUtc > now)
            .Select(session => new SupportVisit(
                session.Id, session.PlatformUserId, session.AdminName, now, session.ExpiresAtUtc, session.ChangesAllowedAtUtc != null))
            .SingleOrDefaultAsync(cancellationToken);
        if (visit is null)
        {
            return null;
        }

        // Two requests with the same code: only the one that clears it gets in.
        var used = await db.SupportSessions
            .Where(session => session.Id == visit.Id && session.HandoffCodeHash == hash && session.EndedAtUtc == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(session => session.HandoffCodeHash, (byte[]?)null)
                    .SetProperty(session => session.HandoffExpiresAtUtc, (DateTime?)null)
                    .SetProperty(session => session.LastSeenAtUtc, now),
                cancellationToken);
        return used == 1 ? visit : null;
    }

    /// <summary>The session if it's open and within its limits now.</summary>
    public Task<SupportVisit?> FindLiveAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var now = Now;
        return Live(now)
            .Where(session => session.Id == sessionId)
            .Select(session => new SupportVisit(
                session.Id, session.PlatformUserId, session.AdminName, session.LastSeenAtUtc, session.ExpiresAtUtc, session.ChangesAllowedAtUtc != null))
            .SingleOrDefaultAsync(cancellationToken);
    }

    /// <summary>Moves the idle limit on; an ended session stays as it is.</summary>
    public Task MarkSeenAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var now = Now;
        return db.SupportSessions
            .Where(session => session.Id == sessionId && session.EndedAtUtc == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(session => session.LastSeenAtUtc, now), cancellationToken);
    }

    /// <summary>Records, on the tenant's chain, a change the session tried and was refused; saved with the next save.</summary>
    public void RecordWriteRefused(Guid sessionId, string method, string route)
    {
        var actor = AuditEntries.Require(audit, "Refusing a support session's change");
        db.AuditLog.Add(AuditEntries.Create(
            actor,
            tenant.TenantId,
            Now,
            WriteRefusedAction,
            nameof(SupportSession),
            sessionId.ToString("D"),
            JsonSerializer.Serialize(new { Method = method, Route = route }, _json)));
    }

    private IQueryable<SupportSession> Live(DateTime now)
    {
        var idleSince = now - SupportSession.Idle;
        return db.SupportSessions.Where(session => session.EndedAtUtc == null && session.ExpiresAtUtc > now && session.LastSeenAtUtc > idleSince);
    }
}
