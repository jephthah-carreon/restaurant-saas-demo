using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.Data.Tenancy;

/// <summary>
/// Reads host names from the main database through the hybrid cache. A known host is kept for five minutes under its
/// tenant's tag; an unknown host for thirty seconds, so a scan of made-up hosts doesn't reach the database on every
/// request. Concurrent lookups of one host share a single query.
/// </summary>
public sealed class TenantHostLookup(HybridCache cache, IServiceScopeFactory scopeFactory) : ITenantHostLookup
{
    internal static readonly TimeSpan KnownHostLifetime = TimeSpan.FromMinutes(5);
    internal static readonly TimeSpan UnknownHostLifetime = TimeSpan.FromSeconds(30);

    private static readonly HybridCacheEntryOptions _knownHost = new()
    {
        Expiration = KnownHostLifetime,
        LocalCacheExpiration = KnownHostLifetime,
    };

    private static readonly HybridCacheEntryOptions _unknownHost = new()
    {
        Expiration = UnknownHostLifetime,
        LocalCacheExpiration = UnknownHostLifetime,
    };

    public async ValueTask<Guid?> FindTenantAsync(string host, CancellationToken cancellationToken)
    {
        if (host.Length is 0 or > TenantHost.MaxHostLength)
        {
            return null;
        }

        // The lifetime and the tag depend on the answer. The shared load stores every answer for the unknown-host
        // lifetime; the caller whose load ran then stores a known host again, for longer and under its tenant's tag.
        var key = HostKey(host);
        var loaded = false;
        var tenantId = await cache.GetOrCreateAsync(
            key,
            async token =>
            {
                loaded = true;
                return await LoadAsync(host, token);
            },
            _unknownHost,
            cancellationToken: cancellationToken);

        if (loaded && tenantId is { } id)
        {
            await cache.SetAsync(key, tenantId, _knownHost, [TenantTag(id)], cancellationToken);
        }

        return tenantId;
    }

    public ValueTask ForgetTenantAsync(Guid tenantId, CancellationToken cancellationToken) =>
        cache.RemoveByTagAsync(TenantTag(tenantId), cancellationToken);

    public ValueTask ForgetHostAsync(string host, CancellationToken cancellationToken) =>
        cache.RemoveAsync(HostKey(host), cancellationToken);

    internal static string HostKey(string host) => $"tenant-host:{host}";

    internal static string TenantTag(Guid tenantId) => $"tenant:{tenantId:N}";

    private async Task<Guid?> LoadAsync(string host, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        // Suspended and deleted tenants aren't served on any host (D1.2g).
        return await db.TenantHosts
            .Where(row => row.Host == host)
            .Where(row => db.Tenants.Any(tenant => tenant.Id == row.TenantId && tenant.Status == TenantStatus.Active))
            .Select(row => (Guid?)row.TenantId)
            .SingleOrDefaultAsync(cancellationToken);
    }
}
