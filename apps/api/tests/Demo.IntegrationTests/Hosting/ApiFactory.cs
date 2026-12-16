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

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("App:BaseDomain", "demo.localhost");
        builder.UseSetting("App:TrustedProxyNetwork", TrustedProxyNetwork);
        builder.UseSetting("ConnectionStrings:Demo", _connectionString);
        builder.UseSetting("ConnectionStrings:DemoPlatform", _platformConnectionString);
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
}
