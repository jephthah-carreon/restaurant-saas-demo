using Demo.Platform.Telemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Demo.Api.Telemetry;

internal static class TelemetryExtensions
{
    public static IServiceCollection AddApiTelemetry(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDemoTelemetry(configuration, "demo-api")
            .WithTracing(tracing => tracing.AddAspNetCoreInstrumentation(options =>
                options.Filter = context => !context.Request.Path.StartsWithSegments("/health")))
            .WithMetrics(metrics => metrics.AddAspNetCoreInstrumentation());

        return services;
    }
}
