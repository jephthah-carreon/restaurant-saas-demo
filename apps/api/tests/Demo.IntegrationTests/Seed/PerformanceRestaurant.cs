using Demo.IntegrationTests.Sql;
using Demo.Seed.Volume;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Seed;

/// <summary>Big Data Bistro with a few orders, made as the Compose profile makes it.</summary>
internal static class PerformanceRestaurant
{
    /// <summary>Fills its database, or returns <see langword="null"/> when that was done before.</summary>
    public static async Task<VolumeTotals?> FillAsync(SqlServerFixture performance, int orders)
    {
        await using var services = SeedRows.Services(performance, DbLogin.TenantApi,
        [
            new("Seed:BaseDomain", "demo.localhost"),
            new("Volume:Orders", $"{orders}"),
            new("Volume:Days", "30"),
        ]);
        return await services.GetRequiredService<OrderVolumeSeeder>().RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Adds it to the catalog, once its summaries are built.</summary>
    public static async Task RegisterAsync(SqlServerFixture sql, SqlServerFixture performance)
    {
        await using var services = SeedRows.Services(sql, DbLogin.TenantApi,
        [
            new("ConnectionStrings:DemoPerformance", performance.ConnectionStringFor(DbLogin.TenantApi)),
            new("ConnectionStrings:DemoPerformancePlatform", performance.ConnectionStringFor(DbLogin.PlatformApi)),
            new("Seed:BaseDomain", "demo.localhost"),
            new("Volume:Register", "true"),
            new("Volume:RegisterWithin", "00:00:00"),
        ]);
        await services.GetRequiredService<VolumeRegistration>().RunAsync(TestContext.Current.CancellationToken);
    }
}
