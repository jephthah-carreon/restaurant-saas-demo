using Demo.Platform.Audit;
using Demo.Platform.Messaging;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Demo.Data.Messaging;

/// <summary>
/// Hands due outbox messages to their handlers, oldest first. Each message runs in its own scope, in its tenant, with a
/// system audit context; a failure is retried with growing waits and given up on after <see cref="MaxAttempts"/>.
/// </summary>
public sealed partial class OutboxProcessor(
    IServiceScopeFactory scopes,
    IEnumerable<OutboxHandlerRegistration> registrations,
    TimeProvider timeProvider,
    ILogger<OutboxProcessor> logger)
{
    public const int MaxAttempts = 10;
    public const int BatchSize = 50;

    /// <summary>How long one handler may run before it counts as failed, so a hung one can't hold the dispatcher.</summary>
    public static readonly TimeSpan HandlerTimeout = TimeSpan.FromMinutes(1);

    private static readonly TimeSpan _longestWait = TimeSpan.FromMinutes(15);

    private readonly Dictionary<string, OutboxHandlerRegistration> _handlers =
        registrations.ToDictionary(registration => registration.MessageType);

    /// <summary>Processes one batch of due messages; returns how many it took, so a full batch means look again.</summary>
    public async Task<int> ProcessDueAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var due = await db.OutboxMessages
            .Where(message => message.ProcessedAtUtc == null && message.DeadAtUtc == null && message.NextAttemptAtUtc <= now)
            .OrderBy(message => message.NextAttemptAtUtc).ThenBy(message => message.Id)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);

        foreach (var message in due)
        {
            await ProcessAsync(message, cancellationToken);
            await db.SaveChangesAsync(CancellationToken.None);
        }

        return due.Count;
    }

    private async Task ProcessAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        try
        {
            if (!_handlers.TryGetValue(message.MessageType, out var handler))
            {
                throw new InvalidOperationException($"No handler is registered for {message.MessageType}.");
            }

            await using var scope = scopes.CreateAsyncScope();
            if (message.TenantId is { } tenantId)
            {
                scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
            }

            scope.ServiceProvider.GetRequiredService<AuditContextHolder>()
                .Use(AuditContext.System($"outbox:{message.MessageType}", message.TraceId));
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(HandlerTimeout);
            await handler.Handle(scope.ServiceProvider, message.Payload, timeout.Token);
            message.ProcessedAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            Failed(message, exception);
        }
    }

    private void Failed(OutboxMessage message, Exception exception)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        message.Attempts++;
        message.LastError = Truncate($"{exception.GetType().Name}: {exception.Message}", OutboxMessage.MaxErrorLength);
        if (message.Attempts >= MaxAttempts)
        {
            message.DeadAtUtc = now;
            LogGaveUp(logger, exception, message.Id, message.MessageType, message.Attempts);
            return;
        }

        message.NextAttemptAtUtc = now + WaitAfter(message.Attempts);
        LogFailed(logger, exception, message.Id, message.MessageType, message.Attempts);
    }

    /// <summary>2, 4, 8 … seconds, at most 15 minutes.</summary>
    public static TimeSpan WaitAfter(int attempts) =>
        TimeSpan.FromSeconds(Math.Min(Math.Pow(2, attempts), _longestWait.TotalSeconds));

    private static string Truncate(string text, int length) => text.Length <= length ? text : text[..length];

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox message {Id} ({MessageType}) failed on attempt {Attempts}")]
    private static partial void LogFailed(ILogger logger, Exception exception, Guid id, string messageType, int attempts);

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox message {Id} ({MessageType}) given up after {Attempts} attempts")]
    private static partial void LogGaveUp(ILogger logger, Exception exception, Guid id, string messageType, int attempts);
}
