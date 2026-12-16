using Demo.Data.Locking;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Demo.Data.Messaging;

/// <summary>
/// Runs in the API (D11.1): processes the outbox when a save signals new messages, and every few seconds otherwise, to
/// pick up retries and messages committed in a caller's own transaction. An application lock keeps it to one runner if
/// the API ever runs on more than one instance.
/// </summary>
public sealed partial class OutboxDispatcher(
    OutboxProcessor processor, OutboxSignal signal, IAppLock appLock, ILogger<OutboxDispatcher> logger) : BackgroundService
{
    public const string LockName = "outbox-dispatcher";

    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var held = await appLock.TryAcquireAsync(LockName, stoppingToken);
                if (held is not null)
                {
                    while (await processor.ProcessDueAsync(stoppingToken) == OutboxProcessor.BatchSize)
                    {
                    }
                }
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                LogPassFailed(logger, exception);
            }

            try
            {
                await signal.WaitAsync(PollInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "An outbox pass failed; trying again at the next poll")]
    private static partial void LogPassFailed(ILogger logger, Exception exception);
}

public static class OutboxDispatcherExtensions
{
    /// <summary>Runs the outbox dispatcher in this host.</summary>
    public static IServiceCollection AddOutboxDispatcher(this IServiceCollection services)
    {
        services.TryAddSingleton<IAppLock, SqlAppLock>();
        services.TryAddSingleton<OutboxProcessor>();
        services.AddHostedService<OutboxDispatcher>();
        return services;
    }
}
