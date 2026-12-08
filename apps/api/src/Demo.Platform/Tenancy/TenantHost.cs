using Demo.Platform.Data;

namespace Demo.Platform.Tenancy;

/// <summary>
/// A host name a tenant is reached at, such as <c>acme.demo.localhost</c>. A catalog row: it is read to find the tenant,
/// before one is known, so it sits outside the tenant row filter.
/// </summary>
public sealed class TenantHost : IHasStandardColumns
{
    /// <summary>The longest host name DNS allows.</summary>
    public const int MaxHostLength = 253;

    public Guid Id { get; init; }

    /// <summary>The host name in lower case and ASCII (punycode for other scripts), without a port or a trailing dot.</summary>
    public required string Host { get; init; }

    public required Guid TenantId { get; init; }

    /// <summary>The host the tenant's links and emails use; a tenant has at most one.</summary>
    public bool IsPrimary { get; set; }

    /// <summary>When the tenant proved it controls the host; <see langword="null"/> until then.</summary>
    public DateTime? VerifiedAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];
}
