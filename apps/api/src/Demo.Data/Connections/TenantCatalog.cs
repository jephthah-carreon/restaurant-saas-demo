using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.Data.Connections;

/// <summary>
/// Reads placements from the main database and keeps each one for five minutes. Unknown tenants are not cached, so a
/// tenant is found as soon as it is created.
/// </summary>
public sealed class TenantCatalog(IServiceScopeFactory scopeFactory, TimeProvider timeProvider) : ITenantCatalog
{
    private static readonly TimeSpan _lifetime = TimeSpan.FromMinutes(5);

    private readonly ConcurrentDictionary<Guid, CachedPlacement> _cache = new();

    public async Task<TenantPlacementInfo?> GetPlacementAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        if (_cache.TryGetValue(tenantId, out var cached) && cached.ExpiresAt > now)
        {
            return cached.Placement;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var placement = await db.TenantPlacements
            .Where(row => row.TenantId == tenantId)
            .Select(row => new TenantPlacementInfo(row.TenantId, row.DatabaseKey, row.Region, row.Tier, row.State))
            .SingleOrDefaultAsync(cancellationToken);

        if (placement is null)
        {
            _cache.TryRemove(tenantId, out _);
            return null;
        }

        _cache[tenantId] = new CachedPlacement(placement, now + _lifetime);
        return placement;
    }

    private sealed record CachedPlacement(TenantPlacementInfo Placement, DateTimeOffset ExpiresAt);
}
