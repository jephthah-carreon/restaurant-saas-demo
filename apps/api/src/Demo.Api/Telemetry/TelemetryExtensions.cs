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
}
