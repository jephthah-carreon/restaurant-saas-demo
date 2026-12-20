using Demo.Data;
using Demo.Platform.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Demo.Jobs;

/// <summary>Deletes job runs a month old, and successful ones a day old unless the job hasn't run since.</summary>
public sealed partial class JobRunRetentionJob(DemoDbContext db, TimeProvider timeProvider, ILogger<JobRunRetentionJob> logger) : IJob
{
    public static readonly TimeSpan SuccessfulRunsKept = TimeSpan.FromDays(1);

    public static readonly TimeSpan RunsKept = TimeSpan.FromDays(30);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var deleted = await db.JobRuns
            .Where(run => run.StartedAtUtc < now - RunsKept
                || (run.Status == JobRunStatus.Succeeded
                    && run.StartedAtUtc < now - SuccessfulRunsKept
                    && db.JobRuns.Any(newer => newer.Job == run.Job && newer.StartedAtUtc > run.StartedAtUtc)))
            .ExecuteDeleteAsync(cancellationToken);
        LogDeleted(logger, deleted);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Runs} old job runs")]
    private static partial void LogDeleted(ILogger logger, int runs);
}
