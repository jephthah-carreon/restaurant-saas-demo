using System.Reflection;
using Microsoft.AspNetCore.DataProtection;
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

    /// <summary>
    /// The keys that encrypt cookies and antiforgery tokens. With <c>DataProtection:KeysPath</c> set (a volume in
    /// Compose), they outlive the container, so a redeploy keeps everyone signed in; without it they stay in the
    /// container's home folder.
    /// </summary>
    public static IServiceCollection AddKeyStorage(this IServiceCollection services, IConfiguration configuration)
    {
        var builder = services.AddDataProtection().SetApplicationName("Demo.Api");
        if (configuration["DataProtection:KeysPath"] is { Length: > 0 } path)
        {
            builder.PersistKeysToFileSystem(new DirectoryInfo(path));
        }

        return services;
    }
}
