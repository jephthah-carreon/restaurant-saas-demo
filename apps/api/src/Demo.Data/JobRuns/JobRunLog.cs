using Demo.Platform.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.Data.JobRuns;

/// <summary>Records each run of a scheduled job. Call it while holding the job's lock.</summary>
public interface IJobRunLog
{
    /// <summary>Records that a run started, and that any earlier run still marked as running was cut short.</summary>
    Task<Guid> StartAsync(string job, TimeSpan interval, CancellationToken cancellationToken);

    /// <summary>Records how the run ended.</summary>
    Task EndAsync(Guid run, JobRunStatus status, string? failure);
}

/// <summary>An <see cref="IJobRunLog"/> on <c>ops.JobRun</c>. Each call has a scope of its own, so it never saves a failed job's changes.</summary>
public sealed class JobRunLog(IServiceScopeFactory scopes, TimeProvider timeProvider) : IJobRunLog
{
    public async Task<Guid> StartAsync(string job, TimeSpan interval, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        foreach (var cutShort in await db.JobRuns.AsTracking()
            .Where(run => run.Job == job && run.Status == JobRunStatus.Running)
            .ToListAsync(cancellationToken))
        {
            cutShort.Status = JobRunStatus.Stopped;
        }

        var started = new JobRun
        {
            Id = SequentialIds.New(),
            Job = job,
            StartedAtUtc = timeProvider.GetUtcNow().UtcDateTime,
            IntervalSeconds = (int)Math.Ceiling(interval.TotalSeconds),
        };
        db.JobRuns.Add(started);
        await db.SaveChangesAsync(cancellationToken);
        return started.Id;
    }

    public async Task EndAsync(Guid run, JobRunStatus status, string? failure)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var ended = await db.JobRuns.AsTracking().SingleAsync(row => row.Id == run);
        ended.Status = status;
        ended.EndedAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        ended.Error = failure is { Length: > JobRun.MaxErrorLength } ? failure[..JobRun.MaxErrorLength] : failure;
        await db.SaveChangesAsync();
    }
}
