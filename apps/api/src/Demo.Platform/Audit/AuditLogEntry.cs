namespace Demo.Platform.Audit;

/// <summary>
/// One row of the append-only audit log (D1.2l, D1.2n): who did what to which row, with the changed fields. Personal
/// data is recorded as changed, never with its values (D9.5 (3)).
/// </summary>
public sealed class AuditLogEntry
{
    public Guid Id { get; set; }

    /// <summary>The tenant the entry belongs to; <see langword="null"/> for platform-only events.</summary>
    public Guid? TenantId { get; set; }

    public DateTime OccurredAtUtc { get; set; }

    public ActorType ActorType { get; set; }

    public Guid? ActorId { get; set; }

    public required string ActorName { get; set; }

    public Guid? UserId { get; set; }

    public Guid? SupportSessionId { get; set; }

    /// <summary>The demo persona session that made the change (D7.2 (1)); <see langword="null"/> for everyone else.</summary>
    public Guid? DemoSessionId { get; set; }

    public string? IpAddress { get; set; }

    public string? UserAgent { get; set; }

    public string? TraceId { get; set; }

    /// <summary>What happened, such as <c>store.updated</c> or <c>order.refunded</c>.</summary>
    public required string Action { get; set; }

    public string? EntityType { get; set; }

    /// <summary>The row's key without its tenant, with the parts of a composite key joined by <c>/</c>.</summary>
    public string? EntityKey { get; set; }

    /// <summary>
    /// JSON: a row change's fields (before and after, or only "changed" for personal data), or a business-intent entry's
    /// details, such as the rows a bulk change touched.
    /// </summary>
    public string? Changes { get; set; }

    /// <summary>Why, in the actor's words, for entries that need one: a refund, a manual discount, a support step-up.</summary>
    public string? Reason { get; set; }

    /// <summary>The entry's place in its tenant's chain (or the platform chain), from 1, with no gaps.</summary>
    public long Seq { get; set; }

    /// <summary>The previous entry's <see cref="Hash"/>; 32 zero bytes for the first entry.</summary>
    public byte[] PrevHash { get; set; } = [];

    /// <summary>HMAC-SHA-256 of the entry's fields and <see cref="PrevHash"/>, with the key named by <see cref="KeyId"/>.</summary>
    public byte[] Hash { get; set; } = [];

    /// <summary>The signing key the hash was made with, so keys can be rotated.</summary>
    public string KeyId { get; set; } = "";

    /// <summary>Which list of fields the hash covers, so adding a column later doesn't change older entries' hashes.</summary>
    public byte ChainVersion { get; set; }
}
