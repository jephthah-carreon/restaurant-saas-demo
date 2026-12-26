using System.Diagnostics;
using Demo.Platform.Telemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Demo.Api.Telemetry;

internal static class TelemetryExtensions
{
    public static IServiceCollection AddApiTelemetry(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDemoTelemetry(configuration, "demo-api")
            .WithTracing(tracing => tracing
                // A connection to a hub is one request that lasts for hours; the calls on it have traces of their own.
                .AddAspNetCoreInstrumentation(options => options.Filter = context =>
                    !context.Request.Path.StartsWithSegments("/health") && !context.Request.Path.StartsWithSegments("/hubs"))
                .AddSource("Microsoft.AspNetCore.SignalR.Server"))
            .WithMetrics(metrics => metrics.AddAspNetCoreInstrumentation());

        return services;
    }

    /// <summary>Names the trace of every response in its <c>traceparent</c> header, as problem details do (D5.5, D20.1).</summary>
    public static IApplicationBuilder UseTraceparentHeader(this IApplicationBuilder app) =>
        app.Use((context, next) =>
        {
            if (Activity.Current is { IdFormat: ActivityIdFormat.W3C, Id: { } id })
            {
                context.Response.OnStarting(() =>
                {
                    context.Response.Headers.TraceParent = id;
                    return Task.CompletedTask;
                });
            }

            return next(context);
        });
}
