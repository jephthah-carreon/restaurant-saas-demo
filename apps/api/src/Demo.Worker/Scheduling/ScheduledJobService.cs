using System.Diagnostics;
using Demo.Data.Locking;
using Demo.Jobs;
using Demo.Platform.Audit;

namespace Demo.Worker.Scheduling;

/// <summary>
/// Runs <typeparamref name="TJob"/> every interval, and first at start when the schedule says so, skipping a run while
/// another holds the job's lock.
/// </summary>
internal sealed partial class ScheduledJobService<TJob>(
    IServiceScopeFactory scopeFactory,
    IAppLock appLock,
    TimeProvider timeProvider,
    JobSchedule schedule,
    ILogger<ScheduledJobService<TJob>> logger) : BackgroundService
    where TJob : class, IJob
{
    private static readonly string _jobName = typeof(TJob).Name;

    private PeriodicTimer? _timer;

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
            await RunOnceAsync(stoppingToken);
        }

        while (await _timer!.WaitForNextTickAsync(stoppingToken))
        {
            await RunOnceAsync(stoppingToken);
        }
    }

    internal async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        using var activity = JobTelemetry.Source.StartActivity($"job {_jobName}");
        try
        {
            await using var handle = await appLock.TryAcquireAsync($"job:{_jobName}", cancellationToken);
            if (handle is null)
            {
                LogSkipped(logger, _jobName);
                return;
            }

            await using var scope = scopeFactory.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<AuditContextHolder>()
                .Use(AuditContext.System($"job:{_jobName}", activity?.TraceId.ToString()));
            await scope.ServiceProvider.GetRequiredService<TJob>().RunAsync(cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            activity?.SetStatus(ActivityStatusCode.Error, exception.Message);
            LogFailed(logger, exception, _jobName);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Skipped {Job}: another run holds its lock")]
    private static partial void LogSkipped(ILogger logger, string job);

    [LoggerMessage(Level = LogLevel.Error, Message = "Job {Job} failed")]
    private static partial void LogFailed(ILogger logger, Exception exception, string job);
}
