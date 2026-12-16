using Demo.Api.Access;
using Demo.Api.OpenApi;
using Demo.Api.Security;
using Demo.Api.Tenancy;
using Demo.Platform.Tenancy;

namespace Demo.Api.Endpoints;

/// <summary>The route groups every API endpoint is mapped into, each tied to the kind of host it answers on.</summary>
internal sealed record ApiRouteGroups(
    RouteGroupBuilder Storefront,
    RouteGroupBuilder Backoffice,
    RouteGroupBuilder Auth,
    RouteGroupBuilder Platform,
    RouteGroupBuilder Webhooks)
{
    public static ApiRouteGroups Map(IEndpointRouteBuilder endpoints) => new(
        Storefront: endpoints.MapGroup("/api/storefront/{storeSlug}").WithGroupName(ApiDocuments.Storefront).RequireTenantHost().EnforceEndpointAccess(),
        Backoffice: endpoints.MapGroup("/api/backoffice").WithGroupName(ApiDocuments.Backoffice).RequireTenantHost().EnforceEndpointAccess(),
        Auth: endpoints.MapGroup("/api/auth").WithGroupName(ApiGroupNames.Auth).RequireTenantHost().EnforceEndpointAccess(),
        Platform: endpoints.MapGroup("/api/platform").WithGroupName(ApiDocuments.Platform).RequireHost(HostKind.Platform).EnforceEndpointAccess(),
        Webhooks: endpoints.MapGroup("/api/webhooks").ExcludeFromDescription().RequireHost(HostKind.Landing).DisableCsrfDefences().EnforceEndpointAccess());
}
