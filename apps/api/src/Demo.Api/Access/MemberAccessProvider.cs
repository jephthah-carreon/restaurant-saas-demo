using Demo.Api.Realtime;
using Demo.Api.Support;
using Demo.Data.Access;
using Demo.Platform.Access;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Identity;

namespace Demo.Api.Access;

/// <summary>
/// The signed-in member's access in the host's tenant, loaded once per request. A support session gets the fixed Platform
/// Support set in every store (D1.2k).
/// </summary>
public interface IMemberAccessProvider
{
    /// <summary>The member's access, or <see langword="null"/> when nobody is signed in or the account has no membership.</summary>
    Task<MemberAccess?> GetAsync(CancellationToken cancellationToken);
}

internal sealed class MemberAccessProvider(
    IHttpContextAccessor http, UserManager<Demo.Platform.Identity.User> users, ITenantContext tenant, IMemberAccessCache cache)
    : IMemberAccessProvider
{
    private Task<MemberAccess?>? _loaded;

    public Task<MemberAccess?> GetAsync(CancellationToken cancellationToken) => _loaded ??= LoadAsync(cancellationToken);

    /// <summary>What a support session can see: every store, with the fixed Platform Support set.</summary>
    public static MemberAccess Of(SupportCaller support) =>
        new(Guid.Empty, support.DisplayName, Guid.Empty, SupportAccess.RoleName, SupportAccess.Granted, StoreScope.All);

    private async Task<MemberAccess?> LoadAsync(CancellationToken cancellationToken)
    {
        var user = http.HttpContext?.User;
        if (user?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        if (SupportAuthentication.Caller(user) is { } support)
        {
            return support.TenantId == tenant.TenantId
                ? Of(support)
                : null;
        }

        if (!Guid.TryParse(users.GetUserId(user), out var userId))
        {
            return null;
        }

        return tenant.TenantId is { } tenantId ? await cache.GetAsync(tenantId, userId, cancellationToken) : null;
    }
}

internal static class MemberAccessServiceCollectionExtensions
{
    public static IServiceCollection AddEndpointAccess(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddSingleton<MemberAccessCache>();
        services.AddSingleton<IMemberAccessCache, ClosingMemberAccessCache>();
        services.AddScoped<IMemberAccessProvider, MemberAccessProvider>();
        return services;
    }
}
