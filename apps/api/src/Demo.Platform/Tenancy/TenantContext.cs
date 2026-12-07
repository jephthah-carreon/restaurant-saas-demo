namespace Demo.Platform.Tenancy;

/// <summary>The scope's tenant, set once by whatever starts the scope: the host resolver for a request, or a job.</summary>
public sealed class TenantContext : ITenantContext
{
    public Guid? TenantId { get; private set; }

    /// <summary>Sets the scope's tenant. A scope serves one tenant, so a different tenant later in the scope throws.</summary>
    public void Use(Guid tenantId)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("A tenant id can't be empty.", nameof(tenantId));
        }

        if (TenantId is { } current && current != tenantId)
        {
            throw new InvalidOperationException("This scope already serves another tenant; a scope serves one tenant.");
        }

        TenantId = tenantId;
    }
}
