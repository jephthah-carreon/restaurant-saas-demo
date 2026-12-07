using Demo.Data;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.UnitTests.Data;

public sealed class DemoDbContextConnectionTests : IDisposable
{
    private const string MainConnectionString = "Server=main-host;Database=Demo";

    private readonly ServiceProvider _services = new ServiceCollection()
        .AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection([new("ConnectionStrings:Demo", MainConnectionString)])
            .Build())
        .AddDemoData()
        .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });

    public void Dispose() => _services.Dispose();

    [Fact]
    public void Contexts_in_separate_scopes_get_separate_connections_from_the_factory()
    {
        using var firstScope = _services.CreateScope();
        using var secondScope = _services.CreateScope();

        var first = firstScope.ServiceProvider.GetRequiredService<DemoDbContext>().Database.GetDbConnection();
        var second = secondScope.ServiceProvider.GetRequiredService<DemoDbContext>().Database.GetDbConnection();

        first.ShouldNotBeSameAs(second);
        first.ConnectionString.ShouldBe(MainConnectionString);
        second.ConnectionString.ShouldBe(MainConnectionString);
    }

    [Fact]
    public void Contexts_sharing_one_options_instance_get_separate_connections()
    {
        using var scope = _services.CreateScope();
        var options = scope.ServiceProvider.GetRequiredService<DbContextOptions<DemoDbContext>>();
        using var first = new DemoDbContext(options, new TenantContext());
        using var second = new DemoDbContext(options, new TenantContext());

        first.Database.GetDbConnection().ShouldNotBeSameAs(second.Database.GetDbConnection());
    }

    [Fact]
    public void A_context_disposes_the_connection_it_was_given()
    {
        using var scope = _services.CreateScope();
        var options = scope.ServiceProvider.GetRequiredService<DbContextOptions<DemoDbContext>>();
        var disposed = false;
        using (var db = new DemoDbContext(options, new TenantContext()))
        {
            db.Database.GetDbConnection().Disposed += (_, _) => disposed = true;
        }

        disposed.ShouldBeTrue();
    }
}
