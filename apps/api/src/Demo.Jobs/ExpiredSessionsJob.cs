using Demo.Data;
using Demo.Platform.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Demo.Jobs;

/// <summary>Deletes every tenant's sessions that were revoked, went unused or reached their end more than a day ago.</summary>
public sealed partial class ExpiredSessionsJob(DemoDbContext db, TimeProvider timeProvider, ILogger<ExpiredSessionsJob> logger) : IJob
{
    /// <summary>How long an ended session's row is kept.</summary>
    public static readonly TimeSpan Kept = TimeSpan.FromDays(1);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var cutoff = timeProvider.GetUtcNow().UtcDateTime - Kept;
        var deleted = await db.UserSessions
            .IgnoreTenantFilter()
            .Where(session => session.RevokedAtUtc < cutoff || session.ExpiresAtUtc < cutoff
                || session.LastSeenAtUtc < cutoff - SessionLifetimes.IdleEnd)
            .ExecuteDeleteAsync(cancellationToken);

        LogDeleted(logger, deleted);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Count} ended sessions")]
    private static partial void LogDeleted(ILogger logger, int count);
}
