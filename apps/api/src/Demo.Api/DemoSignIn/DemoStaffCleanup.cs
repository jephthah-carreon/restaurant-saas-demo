using Demo.Data;
using Demo.Platform.Identity;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.DemoSignIn;

/// <summary>
/// Deletes temporary demo staff identities 24 hours after they were made (D1.2m). Runs at each new demo admin sign-in,
/// as the platform login: the worker's login can't touch staff tables. The audit log doesn't cover staff tables.
/// </summary>
internal sealed class DemoStaffCleanup(DemoDbContext db, TimeProvider timeProvider)
{
    public static readonly TimeSpan Kept = TimeSpan.FromHours(24);

    public Task<int> DeleteExpiredAsync(CancellationToken cancellationToken)
    {
        var expired = timeProvider.GetUtcNow().UtcDateTime - Kept;
        return db.Set<PlatformUser>()
            .Where(user => user.IsDemo && user.CreatedAtUtc < expired)
            .ExecuteDeleteAsync(cancellationToken);
    }
}
