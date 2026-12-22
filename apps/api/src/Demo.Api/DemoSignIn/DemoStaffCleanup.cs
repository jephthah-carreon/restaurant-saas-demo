using Demo.Data;
using Demo.Data.Support;
using Demo.Platform.Identity;
using Demo.Platform.Support;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.DemoSignIn;

/// <summary>
/// Deletes temporary demo staff identities 24 hours after they were made (D1.2m). Runs at each new demo admin sign-in,
/// as the platform login: the worker's login can't touch staff tables. The audit log doesn't cover staff tables.
/// </summary>
internal sealed class DemoStaffCleanup(DemoDbContext db, SupportSessions sessions, TimeProvider timeProvider)
{
    public static readonly TimeSpan Kept = TimeSpan.FromHours(24);

    public async Task<int> DeleteExpiredAsync(CancellationToken cancellationToken)
    {
        var expired = timeProvider.GetUtcNow().UtcDateTime - Kept;
        var users = db.Set<PlatformUser>().Where(user => user.IsDemo && user.CreatedAtUtc < expired);

        // Deleting an admin deletes its sessions, so any whose end isn't written yet (the limits job was down) is ended
        // first: the tenant's audit log and notices then show the end.
        var open = sessions.NotEnded.Where(session => users.Any(user => user.Id == session.PlatformUserId));
        foreach (var id in await open.Select(session => session.Id).ToListAsync(cancellationToken))
        {
            if (await open.SingleOrDefaultAsync(session => session.Id == id, cancellationToken) is not { } session)
            {
                continue;
            }

            sessions.End(session, SupportSessionEnd.TimeLimit);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                // Something else ended it first; that end is the record.
                db.ChangeTracker.Clear();
            }
        }

        return await users.ExecuteDeleteAsync(cancellationToken);
    }
}
