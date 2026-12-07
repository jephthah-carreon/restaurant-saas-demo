namespace Demo.Platform.Tenancy;

/// <summary>A row that belongs to one tenant. Queries see only the current tenant's rows, and saves stamp the tenant.</summary>
public interface ITenantOwned
{
    Guid TenantId { get; }
}
