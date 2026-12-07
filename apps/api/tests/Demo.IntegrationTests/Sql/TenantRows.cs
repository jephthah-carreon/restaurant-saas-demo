using Demo.Data;
using Demo.Platform.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Sql;

internal static class TenantRows
{
    public const string Region = "local";

    public static Tenant NewTenant(string slug) => new()
    {
        Slug = slug,
        Name = $"Tenant {slug}",
        Market = Market.US,
        Currency = "USD",
    };

    /// <summary>Saves a tenant and its placement in the main database as the platform API login, which owns those tables.</summary>
    public static async Task<Guid> AddPlacedTenantAsync(SqlServerFixture sql, string slug)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var tenant = NewTenant(slug);
        db.Tenants.Add(tenant);
        db.TenantPlacements.Add(new TenantPlacement { TenantId = tenant.Id, DatabaseKey = "main", Region = Region });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return tenant.Id;
    }
}
