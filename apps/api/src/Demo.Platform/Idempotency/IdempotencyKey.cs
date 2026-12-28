using Demo.Platform.Tenancy;

namespace Demo.Platform.Idempotency;

/// <summary>
/// A request that must do its work once, and its answer (D15.1 (6)). The system writes these rows, so they have no
/// standard columns.
/// </summary>
public sealed class IdempotencyKey : ITenantOwned
{
    /// <summary>How long an answer is given again. After that the key counts as new.</summary>
    public static readonly TimeSpan Kept = TimeSpan.FromHours(24);

    /// <summary>
    /// How long a request can hold the key without answering. After that it is taken for dead (the server stopped under
    /// it) and the next request with the key does the work.
    /// </summary>
    public static readonly TimeSpan HeldFor = TimeSpan.FromMinutes(2);

    public Guid TenantId { get; init; }

    /// <summary>The key the client sent.</summary>
    public Guid Key { get; init; }

    /// <summary>The request holding the key; only it can answer or let go.</summary>
    public Guid ClaimId { get; set; }

    /// <summary>The SHA-256 of who asked, where, and the body.</summary>
    public required byte[] RequestHash { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    /// <summary>The order the request was about, when its address names one, so erasing its customer finds the answer.</summary>
    public Guid? OrderId { get; set; }

    /// <summary>
    /// The answer, encrypted: it can hold a customer's details or a tracking link. <see langword="null"/> while the
    /// request is still working.
    /// </summary>
    public byte[]? Response { get; set; }
}
