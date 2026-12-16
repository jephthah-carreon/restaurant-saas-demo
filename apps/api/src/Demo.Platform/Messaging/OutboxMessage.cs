namespace Demo.Platform.Messaging;

/// <summary>
/// A message written in the same transaction as the change it announces (D11.1), then handed to its handler by the
/// dispatcher. Payloads are prompts (ids, an etag, a little data), never secrets or personal data, because the table has
/// no row-level security: the dispatcher reads every tenant's messages.
/// </summary>
public sealed class OutboxMessage
{
    public const int MaxMessageTypeLength = 100;
    public const int MaxErrorLength = 1000;

    public Guid Id { get; init; }

    /// <summary>The tenant the message is about; its handler runs in that tenant. <see langword="null"/> for platform messages.</summary>
    public Guid? TenantId { get; init; }

    /// <summary>Names the handler, such as <c>order.status_changed</c>.</summary>
    public required string MessageType { get; init; }

    /// <summary>The message, as JSON.</summary>
    public required string Payload { get; init; }

    public DateTime CreatedAtUtc { get; init; }

    /// <summary>The trace the change ran in; the handler's audit entries carry it, tying them to the change.</summary>
    public string? TraceId { get; init; }

    /// <summary>When the next try is due.</summary>
    public DateTime NextAttemptAtUtc { get; set; }

    public int Attempts { get; set; }

    public string? LastError { get; set; }

    /// <summary>When a handler finished it; <see langword="null"/> while it is pending.</summary>
    public DateTime? ProcessedAtUtc { get; set; }

    /// <summary>When it was given up on after too many failures; it is kept for a person to look at.</summary>
    public DateTime? DeadAtUtc { get; set; }
}
