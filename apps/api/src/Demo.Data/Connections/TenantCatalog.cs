using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.Data.Connections;

/// <summary>
/// Reads placements from the main database and keeps each one for five minutes. Unknown tenants are not cached, so a
/// tenant is found as soon as it is created. Concurrent lookups of one tenant share a single query.
/// </summary>
public sealed class TenantCatalog(IServiceScopeFactory scopeFactory, TimeProvider timeProvider) : ITenantCatalog
{
    private static readonly TimeSpan _lifetime = TimeSpan.FromMinutes(5);

    private readonly ConcurrentDictionary<Guid, CachedPlacement> _cache = new();
    private readonly ConcurrentDictionary<Guid, Lazy<Task<TenantPlacementInfo?>>> _loading = new();
    private long _nextSweepTicks;

    internal int CachedCount => _cache.Count;

    public async Task<TenantPlacementInfo?> GetPlacementAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        if (_cache.TryGetValue(tenantId, out var cached))
        {
            if (cached.ExpiresAt > timeProvider.GetUtcNow())
            {
                return cached.Placement;
            }

            _cache.TryRemove(KeyValuePair.Create(tenantId, cached));
        }

        var load = _loading.GetOrAdd(tenantId, id => new Lazy<Task<TenantPlacementInfo?>>(() => LoadAsync(id)));
        try
        {
            return await load.Value.WaitAsync(cancellationToken);
        }
        finally
        {
            _loading.TryRemove(KeyValuePair.Create(tenantId, load));
        }
    }

    // The query is shared by every caller waiting on it, so no one caller's token may cancel it.
    private async Task<TenantPlacementInfo?> LoadAsync(Guid tenantId)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var placement = await db.TenantPlacements
            .Where(row => row.TenantId == tenantId)
            .Select(row => new TenantPlacementInfo(row.TenantId, row.DatabaseKey, row.Region, row.Tier, row.State))
            .SingleOrDefaultAsync(CancellationToken.None);

        var now = timeProvider.GetUtcNow();
        RemoveExpired(now);
        if (placement is not null)
        {
            _cache[tenantId] = new CachedPlacement(placement, now + _lifetime);
        }

        return placement;
    }

    private void RemoveExpired(DateTimeOffset now)
    {
        var due = Interlocked.Read(ref _nextSweepTicks);
        if (now.UtcTicks < due || Interlocked.CompareExchange(ref _nextSweepTicks, now.UtcTicks + _lifetime.Ticks, due) != due)
        {
            return;
        }

        foreach (var entry in _cache)
        {
            if (entry.Value.ExpiresAt <= now)
            {
                _cache.TryRemove(entry);
            }
        }
    }

    private sealed record CachedPlacement(TenantPlacementInfo Placement, DateTimeOffset ExpiresAt);
}
