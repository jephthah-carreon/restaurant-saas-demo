using Microsoft.Extensions.Logging;

namespace Demo.Jobs;

/// <summary>Does no work; logs that the worker's schedule is running.</summary>
public sealed partial class HeartbeatJob(TimeProvider timeProvider, ILogger<HeartbeatJob> logger) : IJob
{
    public Task RunAsync(CancellationToken cancellationToken)
    {
        if (logger.IsEnabled(LogLevel.Information))
        {
            var now = timeProvider.GetUtcNow();
            LogHeartbeat(logger, now);
        }

        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Heartbeat at {Now}")]
    private static partial void LogHeartbeat(ILogger logger, DateTimeOffset now);
}
