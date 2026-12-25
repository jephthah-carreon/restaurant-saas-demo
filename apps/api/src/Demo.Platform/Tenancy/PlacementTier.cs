namespace Demo.Platform.Tenancy;

/// <summary>Whether a tenant shares its database with other tenants.</summary>
public enum PlacementTier
{
    Shared,

    /// <summary>The tenant has a database of its own.</summary>
    Dedicated,
}
