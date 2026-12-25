using Demo.Api.Realtime;
using Demo.Data;
using Demo.Platform.Identity;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Auth;

/// <summary>
/// The session rows of the request's tenant. A session is live until it is revoked, goes unused too long or reaches its
/// absolute end, and only while its membership is active and still linked to the account signed in.
/// </summary>
internal sealed class SessionStore(DemoDbContext db, TimeProvider timeProvider, LiveConnections connections)
{
    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;

    public async Task<UserSession> StartAsync(Guid membershipId, string device, TimeSpan lifetime, CancellationToken cancellationToken)
    {
        var now = Now;
        var session = new UserSession
        {
            MembershipId = membershipId,
            Device = device,
            CreatedAtUtc = now,
            LastSeenAtUtc = now,
            ExpiresAtUtc = now + lifetime,
        };
        db.UserSessions.Add(session);
        await db.SaveChangesAsync(cancellationToken);
        return session;
    }

    /// <summary>The active membership of the tenant's demo persona with this key, if its account is a demo persona.</summary>
    public Task<DemoPersonaMember?> FindDemoPersonaAsync(string key, CancellationToken cancellationToken) => db.Memberships
        .Where(membership => membership.DemoPersonaKey == key)
        .Join(db.Users.Where(user => user.IsDemoPersona), membership => membership.UserId, user => user.Id,
            (membership, user) => new DemoPersonaMember(membership.Id, user.Id))
        .SingleOrDefaultAsync(cancellationToken);

    /// <summary>The account's active membership in the tenant, if it has one.</summary>
    public Task<Guid?> FindMembershipAsync(Guid userId, CancellationToken cancellationToken) => db.Memberships
        .Where(membership => membership.UserId == userId)
        .Select(membership => (Guid?)membership.Id)
        .SingleOrDefaultAsync(cancellationToken);

    /// <summary>When the live session was last seen, or <see langword="null"/> when it isn't live.</summary>
    public async Task<DateTime?> FindLastSeenAsync(Guid sessionId, Guid userId, CancellationToken cancellationToken)
    {
        var now = Now;
        return await Live(userId, now)
            .Where(session => session.Id == sessionId)
            .Select(session => (DateTime?)session.LastSeenAtUtc)
            .SingleOrDefaultAsync(cancellationToken);
    }

    public Task MarkSeenAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var now = Now;
        return db.UserSessions
            .Where(session => session.Id == sessionId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(session => session.LastSeenAtUtc, now), cancellationToken);
    }

    public async Task<IReadOnlyList<UserSession>> ListAsync(Guid userId, CancellationToken cancellationToken)
    {
        var now = Now;
        return await Live(userId, now)
            .OrderByDescending(session => session.LastSeenAtUtc)
            .AsNoTracking()
            .ToListAsync(cancellationToken);
    }

    /// <summary>Revokes one of the account's live sessions; <see langword="false"/> when it has none with that id.</summary>
    public async Task<bool> RevokeAsync(Guid sessionId, Guid userId, CancellationToken cancellationToken)
    {
        var now = Now;
        var revoked = await Live(userId, now)
            .Where(session => session.Id == sessionId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(session => session.RevokedAtUtc, now), cancellationToken) > 0;
        if (revoked)
        {
            connections.CloseSession(sessionId);
        }

        return revoked;
    }

    /// <summary>The caller closes their live connections, once this is committed.</summary>
    public async Task RevokeOthersAsync(Guid keptSessionId, Guid userId, CancellationToken cancellationToken)
    {
        var now = Now;
        await Live(userId, now)
            .Where(session => session.Id != keptSessionId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(session => session.RevokedAtUtc, now), cancellationToken);
    }

    /// <summary>Revokes every session in the tenant. Their live connections close at the next check.</summary>
    public async Task RevokeAllAsync(CancellationToken cancellationToken)
    {
        var now = Now;
        await Live(now).ExecuteUpdateAsync(setters => setters.SetProperty(session => session.RevokedAtUtc, now), cancellationToken);
    }

    /// <summary>Which of these sessions are live.</summary>
    public async Task<HashSet<Guid>> FindLiveAsync(IReadOnlyCollection<Guid> sessionIds, CancellationToken cancellationToken) =>
        [.. await Live(Now).Where(session => sessionIds.Contains(session.Id)).Select(session => session.Id).ToListAsync(cancellationToken)];

    private IQueryable<UserSession> Live(Guid userId, DateTime now) => Live(now)
        .Where(session => db.Memberships.Any(membership =>
            membership.Id == session.MembershipId && membership.UserId == userId));

    private IQueryable<UserSession> Live(DateTime now) => db.UserSessions
        .Where(session => session.RevokedAtUtc == null && session.ExpiresAtUtc > now
            && session.LastSeenAtUtc > now - SessionLifetimes.IdleEnd);
}

internal sealed record DemoPersonaMember(Guid MembershipId, Guid UserId);
