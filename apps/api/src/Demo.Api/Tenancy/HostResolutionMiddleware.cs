using Demo.Api.Configuration;
using Demo.Api.VisitorRestaurants;
using Demo.Data.Connections;
using Demo.Data.Tenancy;
using Demo.Platform.Tenancy;
using Microsoft.Extensions.Options;

namespace Demo.Api.Tenancy;

/// <summary>
/// An endpoint that names a kind of host answers 404 on any other kind, and on a tenant host no tenant owns. On a
/// tenant's host, the request is scoped to that tenant; on the admin host, it connects as the platform login (D6.5). A
/// visitor's own restaurant (D1.2m) is there only for the browser that was let in: any other gets the 404 of a host no
/// tenant owns, before anything else runs. So does a storefront request to a read-only restaurant.
/// </summary>
internal sealed class HostResolutionMiddleware(RequestDelegate next, IOptions<AppOptions> options)
{
    private static readonly object _tenantKey = new();
    private static readonly object _privateKey = new();
    private static readonly object _readOnlyKey = new();

    private readonly string _baseDomain = options.Value.BaseDomain;

    /// <summary>The tenant whose host the request came to, for code that outlives the request's scope.</summary>
    public static Guid TenantOf(HttpContext context) => context.Items[_tenantKey] is Guid tenantId
        ? tenantId
        : throw new InvalidOperationException("The endpoint must require a tenant's host.");

    /// <summary>Whether the request came to a visitor's own restaurant.</summary>
    public static bool IsPrivate(HttpContext context) => context.Items.ContainsKey(_privateKey);

    /// <summary>Whether the request came to a restaurant nobody changes.</summary>
    public static bool IsReadOnly(HttpContext context) => context.Items.ContainsKey(_readOnlyKey);

    public async Task InvokeAsync(HttpContext context, ITenantHostLookup lookup, TenantContext tenant, DatabaseLoginContext login, VisitorPasses passes, VisitorRestaurantUse use)
    {
        // Request.Host decodes punycode, and throws on a malformed label; the raw header keeps the ASCII form stored.
        var host = RequestHost.Classify(new HostString(context.Request.Headers.Host.ToString()).Host, _baseDomain);
        if (host.Kind == HostKind.Platform)
        {
            login.UsePlatform();
        }

        if (context.GetEndpoint()?.Metadata.GetMetadata<HostRequirement>() is not { } requirement)
        {
            await next(context);
            return;
        }

        if (host.Kind != requirement.Kind)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        if (host.Kind == HostKind.Tenant)
        {
            if (await lookup.FindTenantAsync(host.Name, context.RequestAborted) is not { } found || !MayEnter(context, found, passes))
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            if (found.IsPrivate)
            {
                if (!await use.NoteAsync(found.Id, context.RequestAborted))
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }

                context.Items[_privateKey] = true;
            }

            if (found.IsReadOnly)
            {
                context.Items[_readOnlyKey] = true;
            }

            tenant.Use(found.Id);
            context.Items[_tenantKey] = found.Id;
        }

        await next(context);
    }

    private static bool MayEnter(HttpContext context, HostTenant tenant, VisitorPasses passes) =>
        (!tenant.IsReadOnly || context.GetEndpoint()?.Metadata.GetMetadata<ServesCustomers>() is null)
        && (context.GetEndpoint()?.Metadata.GetMetadata<SwapsVisitCode>() is null
            ? !tenant.IsPrivate || passes.HasCookie(context.Request, tenant.Id)
            : tenant.IsPrivate && passes.EndOf(context.Request, tenant.Id) is not null);
}
