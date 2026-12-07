using System.Reflection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using IPNetwork = System.Net.IPNetwork;

namespace Demo.Api.Configuration;

internal static class HostingExtensions
{
    private static bool IsBuildTimeDocumentGeneration =>
        Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider";

    public static IServiceCollection AddAppOptions(this IServiceCollection services, IConfiguration configuration)
    {
        var appOptions = services.AddOptions<AppOptions>()
            .Bind(configuration.GetSection(AppOptions.SectionName));

        if (!IsBuildTimeDocumentGeneration)
        {
            appOptions
                .ValidateDataAnnotations()
                .Validate(
                    options => string.IsNullOrEmpty(options.TrustedProxyNetwork)
                        || IPNetwork.TryParse(options.TrustedProxyNetwork, out _),
                    "App:TrustedProxyNetwork must be a CIDR range such as 172.29.10.0/24.")
                .ValidateOnStart();
        }

        services.AddOptions<ForwardedHeadersOptions>()
            .Configure<IOptions<AppOptions>>((forwarded, app) =>
            {
                forwarded.KnownIPNetworks.Clear();
                forwarded.KnownProxies.Clear();

                if (IPNetwork.TryParse(app.Value.TrustedProxyNetwork, out var network))
                {
                    forwarded.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                    forwarded.KnownIPNetworks.Add(network);
                }
                else
                {
                    forwarded.ForwardedHeaders = ForwardedHeaders.None;
                }
            });

        return services;
    }
}
