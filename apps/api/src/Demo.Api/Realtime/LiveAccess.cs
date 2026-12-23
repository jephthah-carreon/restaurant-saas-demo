using Demo.Api.Auth;
using Demo.Data;
using Demo.Data.Access;
using Demo.Data.Support;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Realtime;

/// <summary>Whether those behind a restaurant's connections may still have them: what a request checks when it comes in.</summary>
internal sealed class LiveAccess(DemoDbContext db, SessionStore sessions, SupportVisits visits, IMemberAccessCache access)
{
    /// <summary>
    /// The connections whose session ended, whose account changed its password or signed out everywhere (at any
    /// restaurant), or whose member can do something else than when they were opened.
    /// </summary>
    public async Task<List<LiveConnection>> FindLostAsync(
        Guid tenantId, IReadOnlyCollection<LiveConnection> open, CancellationToken cancellationToken)
    {
        var members = open.Where(connection => connection.UserId is not null).ToList();
        var userIds = members.Select(connection => connection.UserId!.Value).Distinct().ToList();
        var live = await sessions.FindLiveAsync([.. members.Select(connection => connection.SessionId!.Value).Distinct()], cancellationToken);
        var stamps = await db.Users
            .Where(user => userIds.Contains(user.Id))
            .Select(user => new { user.Id, user.SecurityStamp })
            .ToDictionaryAsync(user => user.Id, user => user.SecurityStamp, cancellationToken);
        var lost = new List<LiveConnection>();
        foreach (var connection in open)
        {
            var stays = connection.UserId is { } userId
                ? live.Contains(connection.SessionId!.Value)
                    && stamps.GetValueOrDefault(userId) == connection.SecurityStamp
                    && (await access.GetAsync(tenantId, userId, cancellationToken))?.Version == connection.Access?.Version
                : await visits.FindLiveAsync(connection.SessionId!.Value, cancellationToken) is not null;
            if (!stays)
            {
                lost.Add(connection);
            }
        }

        return lost;
    }
}
