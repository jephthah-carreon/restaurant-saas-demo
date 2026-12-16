using System.Net;
using System.Security.Claims;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Demo.IntegrationTests.Hosting;

/// <summary>
/// Adds test-only endpoints to the API's own routes, so they run through its whole pipeline; lets a test pick the client
/// address and sign a user in.
/// </summary>
internal sealed class TestEndpointsStartupFilter : IStartupFilter
{
    public const string RemoteIpHeader = "X-Test-Remote-Ip";

    /// <summary>Signs the request in: a tenant id gives the session that tenant's claim; any other value, no tenant claim.</summary>
    public const string SignedInTenantHeader = "X-Test-Signed-In-Tenant";

    /// <summary>On every response: the route pattern of the endpoint that handled the request; absent when none matched.</summary>
    public const string MatchedRouteHeader = "X-Test-Matched-Route";

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use((context, nextMiddleware) =>
        {
            context.Response.OnStarting(() =>
            {
                // The exception handler clears the endpoint before it writes the problem; its feature keeps the original.
                var endpoint = context.GetEndpoint() ?? context.Features.Get<IExceptionHandlerFeature>()?.Endpoint;
                if (endpoint is RouteEndpoint { RoutePattern.RawText: { } route })
                {
                    context.Response.Headers[MatchedRouteHeader] = route;
                }

                return Task.CompletedTask;
            });

            if (IPAddress.TryParse(context.Request.Headers[RemoteIpHeader], out var address))
            {
                context.Connection.RemoteIpAddress = address;
            }

            if (context.Request.Headers[SignedInTenantHeader] is [{ } signedIn])
            {
                Claim[] claims = Guid.TryParse(signedIn, out var tenantId)
                    ? [new Claim(TenantClaimTypes.TenantId, tenantId.ToString())]
                    : [];
                context.User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "Test"));
            }

            return nextMiddleware(context);
        });

        next(app);

        // Without a second UseRouting, this maps into the route builder of the API's own UseRouting.
        app.UseEndpoints(TestEndpoints.Map);
    };
}
