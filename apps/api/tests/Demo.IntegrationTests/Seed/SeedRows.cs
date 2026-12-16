using Demo.Data;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Audit;
using Demo.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Seed;

/// <summary>The demo seed (Harbor Grill and Sunrise on demo.localhost) for tests that need its tenants and personas.</summary>
internal static class SeedRows
{
    public const string HarborGrillHost = "harbor-grill.demo.localhost";
    public const string SunriseHost = "sunrise.demo.localhost";

    public static async Task SeedAsync(SqlServerFixture sql, string? ownerPassword = null, string? adminPassword = null)
    {
        await using var services = Services(sql, DbLogin.TenantApi,
        [
            new("Seed:BaseDomain", "demo.localhost"),
            new("Seed:UsOwnerPassword", ownerPassword),
            new("Seed:PlatformAdminPassword", adminPassword),
        ]);
        await services.GetRequiredService<DemoSeeder>().RunAsync(TestContext.Current.CancellationToken);
    }

    public static async Task<Guid> TenantIdAsync(SqlServerFixture sql, string slug)
    {
        await using var services = Services(sql, DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DemoDbContext>().Tenants
            .Where(tenant => tenant.Slug == slug).Select(tenant => tenant.Id).SingleAsync(TestContext.Current.CancellationToken);
    }

    public static ServiceProvider Services(SqlServerFixture sql, DbLogin login = DbLogin.TenantApi, KeyValuePair<string, string?>[]? settings = null) =>
        sql.CreateServices(TimeProvider.System, services =>
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection([
                    new("ConnectionStrings:Demo", sql.ConnectionStringFor(login)),
                    new("ConnectionStrings:DemoPlatform", sql.ConnectionStringFor(DbLogin.PlatformApi)),
                    .. TestSigningKeys.Settings,
                    .. settings ?? []])
                .Build();
            services.AddSingleton<IConfiguration>(configuration);
            services.AddScoped<AuditContextHolder>();
            services.AddDemoSeed(configuration);
        }, login);
}
