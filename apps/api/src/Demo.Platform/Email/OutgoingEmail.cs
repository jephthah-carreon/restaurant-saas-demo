using Demo.Platform.Tenancy;

namespace Demo.Platform.Email;

public enum EmailStatus
{
    Pending = 0,
    Sent = 1,
    Failed = 2,
}

/// <summary>
/// A queued email and what became of it: the in-app outbox page reads these rows, and every send records its sender
/// and the sender's message id (D19.2 (5)). The system writes these rows, so they have no standard columns.
/// </summary>
public sealed class OutgoingEmail : ITenantOwned
{
    public const int MaxToLength = 320;
    public const int MaxSubjectLength = 200;
    public const int MaxSenderLength = 20;
    public const int MaxProviderMessageIdLength = 200;
    public const int MaxErrorLength = 1000;

    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    /// <summary>The order it is about, so it goes when the customer's details do; <see langword="null"/> for any other email.</summary>
    public Guid? OrderId { get; init; }

    public required string To { get; init; }

    public required string Subject { get; init; }

    public required string TextBody { get; init; }

    public string? HtmlBody { get; init; }

    /// <summary>Mail for a demo persona or visitor; it never leaves the app.</summary>
    public bool Demo { get; init; }

    public DateTime CreatedAtUtc { get; init; }

    public EmailStatus Status { get; set; }

    public int Attempts { get; set; }

    public DateTime NextAttemptAtUtc { get; set; }

    public string? LastError { get; set; }

    public DateTime? SentAtUtc { get; set; }

    public string? Sender { get; set; }

    public string? ProviderMessageId { get; set; }

    public EmailMessage ToMessage() => new(To, Subject, TextBody, HtmlBody, Demo);
}
