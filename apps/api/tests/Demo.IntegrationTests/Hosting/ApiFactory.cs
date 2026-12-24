using Demo.Data.Messaging;
using Demo.IntegrationTests.Sql;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Hosting;

public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public const string TrustedProxyNetwork = "10.89.0.0/24";

    private const string UnreachableSqlServer =
        "Server=tcp:127.0.0.1,1;User Id=sa;Password=unused;Connect Timeout=2;Encrypt=False";

    private static readonly string[] _rateLimitSettings =
        ["PerIpPerMinute", "SignInPerIpPerMinute", "DemoSignInPerIpPerMinute", "DemoSignInPerIpPerHour", "DemoAdminPerIpPerHour", "VisitorRestaurantsPerIpPerDay", "UploadsPerIpPerMinute", "QuotesPerIpPerMinute", "CheckoutPerIpPerMinute", "CheckoutPerIpPerHour", "RefundsPerIpPerMinute", "LiveConnectionsPerIp"];

    private readonly string _connectionString;
    private readonly string _platformConnectionString;

    public ApiFactory()
        : this(UnreachableSqlServer, UnreachableSqlServer)
    {
    }

    internal ApiFactory(string connectionString, string platformConnectionString)
    {
        _connectionString = connectionString;
        _platformConnectionString = platformConnectionString;
    }

    /// <summary>Where this host keeps uploaded images, deleted with it.</summary>
    public string MediaFolder { get; } = Path.Combine(Path.GetTempPath(), $"demo-media-{Guid.NewGuid():N}");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("App:BaseDomain", "demo.localhost");
        builder.UseSetting("App:TrustedProxyNetwork", TrustedProxyNetwork);
        builder.UseSetting("Payments:Provider", "Test");
        builder.UseSetting("Media:Folder", MediaFolder);
        builder.UseSetting("ConnectionStrings:Demo", _connectionString);
        builder.UseSetting("ConnectionStrings:DemoPlatform", _platformConnectionString);
        // Rate-limit tests set their own; every other test runs unlimited (E4 R9).
        foreach (var limit in _rateLimitSettings)
        {
            builder.UseSetting($"RateLimits:{limit}", "1000000");
        }
        foreach (var (key, value) in TestSigningKeys.Settings)
        {
            builder.UseSetting(key, value);
        }
        builder.ConfigureServices(services =>
        {
            services.AddTransient<IStartupFilter, TestEndpointsStartupFilter>();
            var dispatcher = services.Single(service => service.ImplementationType == typeof(OutboxDispatcher));
            services.Remove(dispatcher);
        });
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        if (Directory.Exists(MediaFolder))
        {
            Directory.Delete(MediaFolder, recursive: true);
        }
    }
}
