using Demo.Data.Connections;
using Demo.Platform.Access;
using Demo.Platform.Tenancy;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Demo.Data.Access;

/// <summary>
/// Members' access, cached for about 30 seconds (D7.5 (4)) and forgotten when roles, scope or memberships change. "Not a
/// member" is cached too, so whatever adds a membership (an accepted invite, say) forgets that member's entry as well.
/// </summary>
public interface IMemberAccessCache
{
    ValueTask<MemberAccess?> GetAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken);

    /// <summary>Forgets one member's access: after their role, stores or membership change, or they join.</summary>
    ValueTask ForgetMemberAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken);

    /// <summary>Forgets every member's access in the tenant: after a role's permissions change.</summary>
    ValueTask ForgetTenantAsync(Guid tenantId, CancellationToken cancellationToken);
}

/// <summary>
/// Keeps each member's stored access, not the resolved permissions, so a system role's set always comes from the
/// running code. Concurrent loads of one member share a single query.
/// </summary>
public sealed class MemberAccessCache(HybridCache cache, IServiceScopeFactory scopeFactory, ILogger<MemberAccessCache> logger)
    : IMemberAccessCache
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(30);

    private static readonly HybridCacheEntryOptions _entry = new() { Expiration = Lifetime, LocalCacheExpiration = Lifetime };

    public async ValueTask<MemberAccess?> GetAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken)
    {
        var stored = await cache.GetOrCreateAsync(
            MemberKey(tenantId, userId),
            (tenantId, userId),
            async (ids, token) => await LoadAsync(ids.tenantId, ids.userId, token),
            _entry,
            [TenantTag(tenantId)],
            cancellationToken);
        return stored?.ToMemberAccess();
    }

    public ValueTask ForgetMemberAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken) =>
        cache.RemoveAsync(MemberKey(tenantId, userId), cancellationToken);

    public ValueTask ForgetTenantAsync(Guid tenantId, CancellationToken cancellationToken) =>
        cache.RemoveByTagAsync(TenantTag(tenantId), cancellationToken);

    internal static string MemberKey(Guid tenantId, Guid userId) => $"member-access:{tenantId:N}:{userId:N}";

    internal static string TenantTag(Guid tenantId) => $"member-access:{tenantId:N}";

    private async Task<StoredMemberAccess?> LoadAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        var stored = await scope.ServiceProvider.GetRequiredService<DemoDbContext>().LoadStoredMemberAccessAsync(userId, cancellationToken);
        if (stored is null)
        {
            return null;
        }

        stored.ReportIgnoredKeys(logger);
        var placement = await scope.ServiceProvider.GetRequiredService<ITenantCatalog>().GetPlacementAsync(tenantId, cancellationToken);
        return stored with { HasPerformancePage = placement?.DatabaseKey == DatabaseKeys.Performance };
    }
}
