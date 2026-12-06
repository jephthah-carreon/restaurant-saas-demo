using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;

namespace Demo.IntegrationTests.Hosting;

/// <summary>Adds test-only endpoints after the API's own pipeline, and lets a test pick the client address.</summary>
internal sealed class TestEndpointsStartupFilter : IStartupFilter
{
    public const string RemoteIpHeader = "X-Test-Remote-Ip";

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use((context, nextMiddleware) =>
        {
            if (IPAddress.TryParse(context.Request.Headers[RemoteIpHeader], out var address))
            {
                context.Connection.RemoteIpAddress = address;
            }

            return nextMiddleware(context);
        });

        next(app);

        app.UseRouting();
        app.UseEndpoints(TestEndpoints.Map);
    };
}
