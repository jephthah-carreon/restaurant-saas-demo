using Demo.Data;
using Demo.Data.Connections;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Sql;

/// <summary>Tenants with a database of their own: the catalog's rows in the main database, and the tenant in both.</summary>
internal static class PlacedTenants
{
    /// <summary>Adds a tenant whose placement names the performance database, with a host when one is given.</summary>
    public static async Task<Guid> AddAsync(
        SqlServerFixture main, SqlServerFixture performance, string? host = null, PlacementState state = PlacementState.Active)
    {
        // EF Core gives a new tenant its id; the same object then goes to the second database with it.
        var tenant = TenantRows.NewTenant($"own-{Guid.NewGuid():N}"[..32]);
        await AddAsync(main, tenant, DatabaseKeys.Performance, PlacementTier.Dedicated, state, host);
        await AddAsync(performance, tenant, DatabaseKeys.Main, PlacementTier.Shared, PlacementState.Active, host);
        return tenant.Id;
    }

    /// <summary>The data services with both databases configured, as the API has them.</summary>
    public static ServiceProvider Services(SqlServerFixture main, SqlServerFixture performance, Action<IServiceCollection>? configure = null) =>
        main.CreateServices(TimeProvider.System, services =>
        {
            services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
                .AddInMemoryCollection(
                [
                    new("ConnectionStrings:Demo", main.ConnectionStringFor(DbLogin.TenantApi)),
                    new("ConnectionStrings:DemoPlatform", main.ConnectionStringFor(DbLogin.PlatformApi)),
                    new("ConnectionStrings:DemoPerformance", performance.ConnectionStringFor(DbLogin.TenantApi)),
                    .. TestSigningKeys.Settings,
                ])
                .Build());
            configure?.Invoke(services);
        });

    public static WebApplicationFactory<Program> Api(SqlServerFixture main, SqlServerFixture performance) =>
        main.Api.WithWebHostBuilder(builder => builder
            .UseSetting("Demo:Enabled", "true")
            .UseSetting("ConnectionStrings:DemoPerformance", performance.ConnectionStringFor(DbLogin.TenantApi)));

    private static async Task AddAsync(
        SqlServerFixture sql, Tenant tenant, string databaseKey, PlacementTier tier, PlacementState state, string? host)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        db.Tenants.Add(tenant);
        db.TenantPlacements.Add(new TenantPlacement
        {
            TenantId = tenant.Id,
            DatabaseKey = databaseKey,
            Region = TenantRows.Region,
            Tier = tier,
            State = state,
        });
        if (host is not null)
        {
            db.TenantHosts.Add(new TenantHost { Host = host, TenantId = tenant.Id, IsPrimary = true });
        }

        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }
}
