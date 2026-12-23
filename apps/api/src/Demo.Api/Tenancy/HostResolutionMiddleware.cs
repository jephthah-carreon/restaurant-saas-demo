using Demo.Api.Configuration;
using Demo.Data.Connections;
using Demo.Data.Tenancy;
using Demo.Platform.Tenancy;
using Microsoft.Extensions.Options;

namespace Demo.Api.Tenancy;

/// <summary>
/// An endpoint that names a kind of host answers 404 on any other kind, and on a tenant host no tenant owns. On a
/// tenant's host, the request is scoped to that tenant; on the admin host, it connects as the platform login (D6.5).
/// </summary>
internal sealed class HostResolutionMiddleware(RequestDelegate next, IOptions<AppOptions> options)
{
    private static readonly object _tenantKey = new();

    private readonly string _baseDomain = options.Value.BaseDomain;

    /// <summary>The tenant whose host the request came to, for code that outlives the request's scope.</summary>
    public static Guid TenantOf(HttpContext context) => context.Items[_tenantKey] is Guid tenantId
        ? tenantId
        : throw new InvalidOperationException("The endpoint must require a tenant's host.");

    public async Task InvokeAsync(HttpContext context, ITenantHostLookup lookup, TenantContext tenant, DatabaseLoginContext login)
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
            if (await lookup.FindTenantAsync(host.Name, context.RequestAborted) is not { } tenantId)
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            tenant.Use(tenantId);
            context.Items[_tenantKey] = tenantId;
        }

        await next(context);
    }
}
