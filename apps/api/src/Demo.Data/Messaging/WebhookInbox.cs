using System.Security.Cryptography;
using Demo.Platform.Messaging;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Demo.Data.Messaging;

/// <inheritdoc cref="IWebhookInbox"/>
public sealed class WebhookInbox(DemoDbContext db, TimeProvider timeProvider) : IWebhookInbox
{
    public Task<bool> SeenAsync(string provider, string externalEventId, CancellationToken cancellationToken) =>
        db.ProcessedWebhooks.AnyAsync(
            webhook => webhook.Provider == provider && webhook.ExternalEventId == externalEventId, cancellationToken);

    public void Record(string provider, string externalEventId, ReadOnlySpan<byte> payload)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);
        ArgumentException.ThrowIfNullOrWhiteSpace(externalEventId);
        db.ProcessedWebhooks.Add(new ProcessedWebhook
        {
            Provider = provider,
            ExternalEventId = externalEventId,
            ReceivedAtUtc = timeProvider.GetUtcNow().UtcDateTime,
            PayloadHash = SHA256.HashData(payload),
        });
    }

    /// <summary>
    /// Whether a save failed because another delivery of the same event was recorded first, and not on some other unique
    /// key in the same save. The failed entries stay tracked, so the scope's context isn't usable afterwards.
    /// </summary>
    public static bool IsDuplicate(DbUpdateException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception.InnerException is SqlException { Number: 2627 } sql
            && sql.Message.Contains($"PK_{nameof(ProcessedWebhook)}", StringComparison.Ordinal);
    }
}
