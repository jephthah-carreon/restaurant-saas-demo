using Demo.Platform.Data;

namespace Demo.Platform.Tenancy;

/// <summary>One of a tenant's restaurant locations, reached at <c>/{slug}</c> on the tenant's host name.</summary>
public sealed class Store : IHasStandardColumns, ITenantOwned, IArchivable
{
    public const int DefaultCloseoutHour = 4;

    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    /// <summary>The path segment, unique within the tenant.</summary>
    public required string Slug { get; set; }

    public required string Name { get; set; }

    /// <summary>The IANA time zone id, such as <c>America/New_York</c>.</summary>
    public required string TimeZone { get; set; }

    /// <summary>The tax rules the store sells under; it starts as the tenant's market.</summary>
    public required Market TaxMarket { get; set; }

    /// <summary>The local hour at which the store's business day ends and closeout runs.</summary>
    public int CloseoutHour { get; set; } = DefaultCloseoutHour;

    public StoreStatus Status { get; set; } = StoreStatus.Active;

    public DateTime? ArchivedAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];
}
