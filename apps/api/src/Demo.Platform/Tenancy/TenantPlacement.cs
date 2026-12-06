using Demo.Platform.Data;

namespace Demo.Platform.Tenancy;

/// <summary>Where a tenant's data lives: the catalog's record of its database.</summary>
public sealed class TenantPlacement : IHasStandardColumns
{
    public required Guid TenantId { get; init; }

    /// <summary>The key the connection factory maps to a connection string.</summary>
    public required string DatabaseKey { get; set; }

    public required string Region { get; set; }

    public PlacementTier Tier { get; set; } = PlacementTier.Shared;

    public PlacementState State { get; set; } = PlacementState.Active;

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];
}
