using Demo.Data;
using Demo.Platform.Data;
using Demo.Platform.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Demo.Api.Auth;

/// <summary>
/// Counts failed sign-in attempts toward the lockout in one UPDATE on the account row, so attempts sent at the same time
/// all count; Identity's own count saves the row under its concurrency stamp and drops the losers of a race.
/// </summary>
internal sealed class FailedAttempts(DemoDbContext db, IOptions<IdentityOptions> identityOptions, TimeProvider timeProvider)
{
    /// <summary>
    /// Adds a failure; the one that reaches the limit locks the account and starts the count again, as Identity does. An
    /// account that doesn't exist updates no row, so an unknown email costs the same round trip as a wrong password.
    /// </summary>
    public Task CountAsync(Guid userId, CancellationToken cancellationToken) => CountAsync<User>(userId, cancellationToken);

    /// <inheritdoc cref="CountAsync(Guid, CancellationToken)"/>
    public async Task CountAsync<TUser>(Guid userId, CancellationToken cancellationToken)
        where TUser : IdentityUser<Guid>, IHasStandardColumns
    {
        var lockout = identityOptions.Value.Lockout;
        var now = timeProvider.GetUtcNow();
        // On the wall clock, as UserManager.IsLockedOutAsync reads it.
        DateTimeOffset? lockoutEnd = DateTimeOffset.UtcNow + lockout.DefaultLockoutTimeSpan;
        var limit = lockout.MaxFailedAccessAttempts;
        await db.Set<TUser>()
            .Where(user => user.Id == userId && user.LockoutEnabled)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(user => user.LockoutEnd, user => user.AccessFailedCount + 1 >= limit && user.LockoutEnd != User.StaffLockEnd ? lockoutEnd : user.LockoutEnd)
                    .SetProperty(user => user.AccessFailedCount, user => user.AccessFailedCount + 1 >= limit ? 0 : user.AccessFailedCount + 1)
                    .SetProperty(user => user.ConcurrencyStamp, Guid.NewGuid().ToString())
                    .SetProperty(user => EF.Property<DateTime>(user, nameof(IHasStandardColumns.UpdatedAtUtc)), now.UtcDateTime),
                cancellationToken);
    }
}
