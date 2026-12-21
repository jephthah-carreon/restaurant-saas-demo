using Demo.Data;
using Demo.Data.Support;
using Demo.Platform.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Demo.Jobs;

/// <summary>
/// Writes the end of each support session that reached its time or idle limit (D1.2k). Such a session stopped working
/// at the limit; this closes its record and tells the tenant's audit log.
/// </summary>
public sealed partial class SupportSessionLimitsJob(
    DemoDbContext db, SupportSessions sessions, ILogger<SupportSessionLimitsJob> logger) : IJob
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var ended = 0;
        foreach (var id in await sessions.PastLimit().Select(session => session.Id).ToListAsync(cancellationToken))
        {
            if (await sessions.PastLimit().SingleOrDefaultAsync(session => session.Id == id, cancellationToken) is not { } session)
            {
                continue;
            }

            sessions.End(session, SupportSessionEnd.TimeLimit);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                ended++;
            }
            catch (DbUpdateConcurrencyException)
            {
                // An admin's request closed it first, with the same entry.
                db.ChangeTracker.Clear();
            }
        }

        LogEnded(logger, ended);
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Ended {Count} support sessions at their limit")]
    private static partial void LogEnded(ILogger logger, int count);
}
