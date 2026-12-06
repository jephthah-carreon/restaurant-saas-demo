using Demo.Platform.Tenancy;

namespace Demo.Data.Connections;

/// <summary>A tenant's placement as the catalog caches it.</summary>
public sealed record TenantPlacementInfo(
    Guid TenantId,
    string DatabaseKey,
    string Region,
    PlacementTier Tier,
    PlacementState State);
