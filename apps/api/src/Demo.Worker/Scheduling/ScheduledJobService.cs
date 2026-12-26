using System.Diagnostics;
using Demo.Data.JobRuns;
using Demo.Data.Locking;
using Demo.Jobs;
using Demo.Platform.Audit;
using Demo.Platform.Jobs;

namespace Demo.Worker.Scheduling;

/// <summary>
/// Runs <typeparamref name="TJob"/> every interval, and first at start when the schedule says so, skipping a run while
/// another holds the job's lock and trying a failed one again sooner. Each run is recorded, but a run goes ahead when
/// its record can't be written.
/// </summary>
internal sealed partial class ScheduledJobService<TJob>(
    IServiceScopeFactory scopeFactory,
    IAppLock appLock,
    IJobRunLog runs,
    TimeProvider timeProvider,
    JobSchedule schedule,
    ILogger<ScheduledJobService<TJob>> logger) : BackgroundService, IScheduledJobService
    where TJob : class, IJob
{
    private const int EndAttempts = 3;

    private static readonly TimeSpan _endRetryDelay = TimeSpan.FromSeconds(1);

    private static readonly string _jobName = typeof(TJob).Name;

    private PeriodicTimer? _timer;

    public JobSchedule Schedule => schedule;

    public override Task StartAsync(CancellationToken cancellationToken)
    {
        _timer = new PeriodicTimer(schedule.Interval, timeProvider);
        return base.StartAsync(cancellationToken);
    }

    public override void Dispose()
    {
        _timer?.Dispose();
        base.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (schedule.RunAtStart)
        {
            await RunWithRetriesAsync(stoppingToken);
        }

        while (await _timer!.WaitForNextTickAsync(stoppingToken))
        {
            await RunWithRetriesAsync(stoppingToken);
        }
    }

    /// <summary>Tries a failed run again before the next interval, which can be a day away.</summary>
    private async Task RunWithRetriesAsync(CancellationToken stoppingToken)
    {
        for (var failures = 1; !await RunOnceAsync(stoppingToken) && schedule.WaitAfter(failures) < schedule.Interval; failures++)
        {
            await Task.Delay(schedule.WaitAfter(failures), timeProvider, stoppingToken);
        }
    }

    /// <summary>Returns whether the job can wait for its next interval: it did its work, or another holds the lock.</summary>
    internal async Task<bool> RunOnceAsync(CancellationToken cancellationToken)
    {
        using var activity = JobTelemetry.Source.StartActivity($"job {_jobName}");
        try
        {
            var handle = await appLock.TryAcquireAsync($"job:{_jobName}", cancellationToken);
            if (handle is null)
            {
                LogSkipped(logger, _jobName);
                return true;
            }

            await using var release = new Release(handle, logger);
            var run = await StartedAsync(cancellationToken);
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                scope.ServiceProvider.GetRequiredService<AuditContextHolder>()
                    .Use(AuditContext.System($"job:{_jobName}", activity?.TraceId.ToString()));
                await scope.ServiceProvider.GetRequiredService<TJob>().RunAsync(cancellationToken);
            }
            catch (Exception exception)
            {
                await EndedAsync(
                    run,
                    cancellationToken.IsCancellationRequested ? JobRunStatus.Stopped : JobRunStatus.Failed,
                    exception is OperationCanceledException && cancellationToken.IsCancellationRequested
                        ? null
                        : $"{exception.GetType().Name}: {exception.Message}");
                throw;
            }

            await EndedAsync(run, JobRunStatus.Succeeded);
            return true;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            activity?.SetStatus(ActivityStatusCode.Error, exception.Message);
            LogFailed(logger, exception, _jobName);
            return exception is JobFoundProblemException;
        }
    }

    private async Task<Guid?> StartedAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await runs.StartAsync(_jobName, schedule.Interval, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogNotRecorded(logger, exception, _jobName);
            return null;
        }
    }

    private async Task EndedAsync(Guid? run, JobRunStatus status, string? error = null)
    {
        if (run is not { } id)
        {
            return;
        }

        // Tried again, since a run whose end is missing looks cut short.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await runs.EndAsync(id, status, error);
                return;
            }
            catch (Exception) when (attempt < EndAttempts)
            {
                await Task.Delay(_endRetryDelay, timeProvider, CancellationToken.None);
            }
            catch (Exception exception)
            {
                LogNotRecorded(logger, exception, _jobName);
                return;
            }
        }
    }

    /// <summary>Lets go of the lock. When that fails the lock goes with its connection, and the run ended as it did.</summary>
    private sealed class Release(IAsyncDisposable handle, ILogger logger) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try
            {
                await handle.DisposeAsync();
            }
            catch (Exception exception)
            {
                LogNotReleased(logger, exception, _jobName);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The lock of {Job} couldn't be released")]
    private static partial void LogNotReleased(ILogger logger, Exception exception, string job);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A run of {Job} couldn't be recorded")]
    private static partial void LogNotRecorded(ILogger logger, Exception exception, string job);

    [LoggerMessage(Level = LogLevel.Information, Message = "Skipped {Job}: another run holds its lock")]
    private static partial void LogSkipped(ILogger logger, string job);

    [LoggerMessage(Level = LogLevel.Error, Message = "Job {Job} failed")]
    private static partial void LogFailed(ILogger logger, Exception exception, string job);
}
