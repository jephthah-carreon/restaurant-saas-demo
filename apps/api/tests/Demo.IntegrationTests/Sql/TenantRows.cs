using Demo.Data;
using Demo.Data.Menus;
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
        TimeZone = "America/New_York",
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

    /// <summary>The menu and tax categories every tenant gets when it is created.</summary>
    public static async Task ProvisionMenuAsync(SqlServerFixture sql, Guid tenantId)
    {
        await using var services = sql.CreateServices(TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        await scope.ServiceProvider.GetRequiredService<DemoDbContext>().ProvisionMenuAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Makes the tenant one of the demo's own shared tenants, as the platform API login.</summary>
    public static async Task MarkSeededAsync(SqlServerFixture sql, Guid tenantId, bool seeded = true)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var tenant = await db.Tenants.FindAsync([tenantId], TestContext.Current.CancellationToken);
        tenant!.IsSeeded = seeded;
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Switches a feature off in the tenant's plan.</summary>
    public static async Task DisableFeatureAsync(SqlServerFixture sql, Guid tenantId, string feature)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var tenant = await db.Tenants.FindAsync([tenantId], TestContext.Current.CancellationToken);
        tenant!.DisabledFeatures = [.. tenant.DisabledFeatures, feature];
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Sets the tenant's status as the platform API login.</summary>
    public static async Task SetStatusAsync(SqlServerFixture sql, Guid tenantId, TenantStatus status)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var tenant = await db.Tenants.FindAsync([tenantId], TestContext.Current.CancellationToken);
        tenant!.Status = status;
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Moves a tenant to another market as the platform API login, whatever its stores and menu hold.</summary>
    public static async Task SetMarketAsync(SqlServerFixture sql, Guid tenantId, Market market, string currency)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var tenant = await db.Tenants.FindAsync([tenantId], TestContext.Current.CancellationToken);
        (tenant!.Market, tenant.Currency) = (market, currency);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Saves a host name for a tenant as the platform API login.</summary>
    public static async Task AddHostAsync(SqlServerFixture sql, Guid tenantId, string host, bool isPrimary = true)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        db.TenantHosts.Add(new TenantHost { Host = host, TenantId = tenantId, IsPrimary = isPrimary });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Saves a store in the tenant's scope as the tenant API login.</summary>
    public static async Task AddStoreAsync(SqlServerFixture sql, Guid tenantId, string slug)
    {
        await using var services = sql.CreateServices(TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        db.Stores.Add(new Store { Slug = slug, Name = $"Store {slug}", TimeZone = "America/New_York", TaxMarket = Market.US });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }
}
