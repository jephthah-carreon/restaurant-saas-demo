namespace Demo.Platform.Tenancy;

/// <summary>Whether a tenant's placement is in service.</summary>
public enum PlacementState
{
    Active,

    /// <summary>Staff can sign in and read, and customers get no storefront: the tenant takes no orders.</summary>
    ReadOnly,
}
