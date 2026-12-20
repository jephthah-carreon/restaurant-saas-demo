namespace Demo.Platform.Tenancy;

/// <summary>Whether a tenant can trade.</summary>
public enum TenantStatus
{
    Active,
    Suspended,

    /// <summary>Soft-deleted: out of every list, its hosts no longer served.</summary>
    Deleted,
}
