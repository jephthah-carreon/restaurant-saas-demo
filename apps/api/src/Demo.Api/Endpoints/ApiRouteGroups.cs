using Demo.Api.Access;
using Demo.Api.OpenApi;
using Demo.Api.PlatformTenants;
using Demo.Api.Security;
using Demo.Api.Tenancy;
using Demo.Api.Text;
using Demo.Api.VisitorRestaurants;
using Demo.Platform.Tenancy;

namespace Demo.Api.Endpoints;

/// <summary>The route groups every API endpoint is mapped into, each tied to the kind of host it answers on.</summary>
/// <param name="Restaurant">What customers see of the restaurant as a whole.</param>
/// <param name="Storefront">What customers see of one store.</param>
/// <param name="Backoffice">What staff use.</param>
/// <param name="Auth">Signing in and out of a restaurant.</param>
/// <param name="Platform">What platform staff use.</param>
/// <param name="Webhooks">What outside services call.</param>
/// <param name="Hubs">Connections that stay open for live changes.</param>
internal sealed record ApiRouteGroups(
    RouteGroupBuilder Restaurant,
    RouteGroupBuilder Storefront,
    RouteGroupBuilder Backoffice,
    RouteGroupBuilder Auth,
    RouteGroupBuilder Platform,
    RouteGroupBuilder Webhooks,
    RouteGroupBuilder Hubs)
{
    public static ApiRouteGroups Map(IEndpointRouteBuilder endpoints) => new(
        Restaurant: endpoints.MapGroup("/api/storefront").WithGroupName(ApiDocuments.Storefront).RequireTenantHost().ServesCustomers().EnforceEndpointAccess(),
        Storefront: endpoints.MapGroup("/api/storefront/{storeSlug}").WithGroupName(ApiDocuments.Storefront).RequireTenantHost().ServesCustomers().EnforceEndpointAccess(),
        Backoffice: endpoints.MapGroup("/api/backoffice").WithGroupName(ApiDocuments.Backoffice).RequireTenantHost().EnforceEndpointAccess()
                .AddEndpointFilter<RouteGroupBuilder, ReadOnlyRestaurantFilter>()
                .AddEndpointFilter<RouteGroupBuilder, VisitorTextFilter>(),
        Auth: endpoints.MapGroup("/api/auth").WithGroupName(ApiGroupNames.Auth).RequireTenantHost().EnforceEndpointAccess(),
        Platform: endpoints.MapGroup("/api/platform").WithGroupName(ApiDocuments.Platform).RequireHost(HostKind.Platform).EnforceEndpointAccess()
                .AddEndpointFilter<RouteGroupBuilder, VisitorRestaurantFilter>()
                .AddEndpointFilter<RouteGroupBuilder, OwnDatabaseFilter>(),
        Webhooks: endpoints.MapGroup("/api/webhooks").ExcludeFromDescription().RequireHost(HostKind.Landing).DisableCsrfDefences().EnforceEndpointAccess(),
        Hubs: endpoints.MapGroup("/hubs").ExcludeFromDescription().RequireHost(HostKind.Tenant).EnforceEndpointAccess());
}
