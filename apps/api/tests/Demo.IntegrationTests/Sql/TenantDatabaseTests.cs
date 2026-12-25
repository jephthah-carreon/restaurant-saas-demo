using Demo.Data;
using Demo.Data.Connections;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Sql;

/// <summary>A scope's connections go to the database the catalog has for its tenant (D6.2).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class TenantDatabaseTests(SqlServerFixture sql) : IAsyncLifetime
{
    private SqlServerFixture _performance = null!;
    private Guid _own;
    private Guid _shared;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _performance = await sql.PerformanceAsync();
        _own = await PlacedTenants.AddAsync(sql, _performance);
        _shared = await TenantRows.AddPlacedTenantAsync(sql, "shared");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task What_a_tenant_with_its_own_database_saves_is_there_and_not_in_the_main_one()
    {
        await using var services = PlacedTenants.Services(sql, _performance);

        await AddStoreAsync(services, _own, "own-store");
        await AddStoreAsync(services, _shared, "shared-store");

        (await StoresAsync(services, _own)).ShouldBe(["own-store"]);
        (await StoresAsync(services, _shared)).ShouldBe(["shared-store"]);
        (await StoreRowsAsync(_performance, _own)).ShouldBe(1);
        (await StoreRowsAsync(sql, _own)).ShouldBe(0);
        (await StoreRowsAsync(_performance, _shared)).ShouldBe(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Raw_sql_goes_to_the_tenants_database_whether_the_connection_opens_async_or_not(bool openAsync)
    {
        await using var services = PlacedTenants.Services(sql, _performance);
        await using var scope = Scope(services, _own);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();

        var database = openAsync
            ? await db.Database.SqlQuery<string>($"SELECT DB_NAME() AS Value").SingleAsync(Token)
            : db.Database.SqlQuery<string>($"SELECT DB_NAME() AS Value").AsEnumerable().Single();

        database.ShouldBe("DemoTestsPerformance");
    }

    [Fact]
    public async Task A_scope_that_read_the_catalog_first_moves_when_its_tenant_is_set()
    {
        await using var services = PlacedTenants.Services(sql, _performance);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        (await DatabaseOfAsync(db)).ShouldBe("DemoTests");

        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_own);

        (await DatabaseOfAsync(db)).ShouldBe("DemoTestsPerformance");
    }

    [Fact]
    public async Task The_platform_login_stays_in_the_main_database()
    {
        await using var services = PlacedTenants.Services(sql, _performance);
        await using var scope = Scope(services, _own);
        scope.ServiceProvider.GetRequiredService<DatabaseLoginContext>().UsePlatform();

        (await DatabaseOfAsync(scope.ServiceProvider.GetRequiredService<DemoDbContext>())).ShouldBe("DemoTests");
    }

    [Fact]
    public async Task A_placement_without_a_connection_string_fails_and_never_reads_the_main_database()
    {
        await using var services = sql.CreateServices(TimeProvider.System);

        (await Should.ThrowAsync<InvalidOperationException>(() => StoresAsync(services, _own)))
            .Message.ShouldBe("ConnectionStrings:DemoPerformance is not set.");
    }

    [Fact]
    public async Task A_tenant_the_catalog_doesnt_have_yet_uses_the_main_database()
    {
        await using var services = PlacedTenants.Services(sql, _performance);
        await using var scope = Scope(services, Guid.NewGuid());

        (await DatabaseOfAsync(scope.ServiceProvider.GetRequiredService<DemoDbContext>())).ShouldBe("DemoTests");
    }

    private static AsyncServiceScope Scope(ServiceProvider services, Guid tenantId)
    {
        var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        return scope;
    }

    private static Task<string> DatabaseOfAsync(DemoDbContext db) =>
        db.Database.SqlQuery<string>($"SELECT DB_NAME() AS Value").SingleAsync(Token);

    private static async Task AddStoreAsync(ServiceProvider services, Guid tenantId, string slug)
    {
        await using var scope = Scope(services, tenantId);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        db.Stores.Add(new Store { Slug = slug, Name = slug, TimeZone = "America/New_York", TaxMarket = Market.US });
        await db.SaveChangesAsync(Token);
    }

    private static async Task<List<string>> StoresAsync(ServiceProvider services, Guid tenantId)
    {
        await using var scope = Scope(services, tenantId);
        return await scope.ServiceProvider.GetRequiredService<DemoDbContext>().Stores.Select(store => store.Slug).ToListAsync(Token);
    }

    /// <summary>The tenant's store rows in one database, read by the login that sees every tenant's.</summary>
    private static async Task<int> StoreRowsAsync(SqlServerFixture database, Guid tenantId)
    {
        await using var services = database.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DemoDbContext>().Stores
            .IgnoreTenantFilter().CountAsync(store => store.TenantId == tenantId, Token);
    }
}
