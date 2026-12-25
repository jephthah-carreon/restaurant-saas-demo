namespace Demo.Data.Connections;

/// <summary>Looks up where each tenant's data lives.</summary>
public interface ITenantCatalog
{
    /// <summary>Returns the tenant's placement, or <see langword="null"/> when the catalog has no such tenant.</summary>
    Task<TenantPlacementInfo?> GetPlacementAsync(Guid tenantId, CancellationToken cancellationToken);

    /// <summary>Whether this is the restaurant with the performance page: the one in the performance database (D13.1).</summary>
    async Task<bool> HasPerformancePageAsync(Guid tenantId, CancellationToken cancellationToken) =>
        (await GetPlacementAsync(tenantId, cancellationToken))?.DatabaseKey == DatabaseKeys.Performance;
}
