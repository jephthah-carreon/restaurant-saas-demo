using Demo.Api.OpenApi;

namespace Demo.Api.Endpoints;

/// <summary>The route groups every API endpoint is mapped into.</summary>
internal sealed record ApiRouteGroups(
    RouteGroupBuilder Storefront,
    RouteGroupBuilder Backoffice,
    RouteGroupBuilder Auth,
    RouteGroupBuilder Platform,
    RouteGroupBuilder Webhooks)
{
    public static ApiRouteGroups Map(IEndpointRouteBuilder endpoints) => new(
        Storefront: endpoints.MapGroup("/api/storefront/{storeSlug}").WithGroupName(ApiDocuments.Storefront),
        Backoffice: endpoints.MapGroup("/api/backoffice").WithGroupName(ApiDocuments.Backoffice),
        Auth: endpoints.MapGroup("/api/auth").WithGroupName(ApiGroupNames.Auth),
        Platform: endpoints.MapGroup("/api/platform").WithGroupName(ApiDocuments.Platform),
        Webhooks: endpoints.MapGroup("/api/webhooks").ExcludeFromDescription());
}
