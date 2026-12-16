namespace Demo.Platform.Audit;

/// <summary>A business-intent audit entry: what the actor meant to do, beyond the field changes (D5.3 (2)).</summary>
/// <param name="Action">What happened, such as <c>order.refunded</c> or <c>support.write_refused</c>.</param>
/// <param name="EntityType">The kind of row it concerns, if any.</param>
/// <param name="EntityKey">The row's key, if any.</param>
/// <param name="Reason">Why, in the actor's words, when the action needs one.</param>
/// <param name="Details">Anything else worth keeping, written as JSON. Never personal data (D9.5 (3)).</param>
public sealed record AuditIntent(
    string Action, string? EntityType = null, string? EntityKey = null, string? Reason = null, object? Details = null);

/// <summary>
/// Writes business-intent entries with the scope's audit context. Without one, it fails (fail closed). Field changes
/// are audited on their own when the scope saves.
/// </summary>
public interface IAuditWriter
{
    /// <summary>Adds the entry to the scope's next save, so it is written in the same transaction as the change it explains.</summary>
    void Record(AuditIntent intent);

    /// <summary>
    /// Records the entry and saves now, for an event with no other change, such as a refused write. Any other change the
    /// scope has pending is saved with it.
    /// </summary>
    Task WriteAsync(AuditIntent intent, CancellationToken cancellationToken);
}
