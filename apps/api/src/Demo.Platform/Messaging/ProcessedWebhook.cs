namespace Demo.Platform.Messaging;

/// <summary>
/// A webhook event already handled (D25.2 (3)), keyed by its provider and the provider's event id, so a redelivered
/// event is recognised and skipped.
/// </summary>
public sealed class ProcessedWebhook
{
    public const int MaxProviderLength = 32;
    public const int MaxExternalEventIdLength = 200;

    /// <summary>Who sent it, such as <c>stripe-us</c>.</summary>
    public required string Provider { get; init; }

    public required string ExternalEventId { get; init; }

    public DateTime ReceivedAtUtc { get; init; }

    /// <summary>SHA-256 of the body as received, kept to look into an id that a provider reused for a different event.</summary>
    public required byte[] PayloadHash { get; init; }
}

/// <summary>Records handled webhook events, in the same transaction as their effects.</summary>
public interface IWebhookInbox
{
    /// <summary>Whether this event was already handled.</summary>
    Task<bool> SeenAsync(string provider, string externalEventId, CancellationToken cancellationToken);

    /// <summary>
    /// Marks the event handled with the scope's next save. If another delivery got there first, that save fails with a
    /// duplicate key, and nothing it carried is kept.
    /// </summary>
    void Record(string provider, string externalEventId, ReadOnlySpan<byte> payload);
}
