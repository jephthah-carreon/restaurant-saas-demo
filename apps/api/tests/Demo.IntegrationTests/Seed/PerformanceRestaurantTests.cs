using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Data;
using Demo.Data.Connections;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Reporting;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Tenancy;
using Demo.Seed.Volume;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Seed;

/// <summary>The large restaurant in its own database: filled once, and in the catalog only when its reports are ready (D13.1 (3)).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class PerformanceRestaurantTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const int Orders = 300;

    private SqlServerFixture _performance = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _performance = await sql.PerformanceAsync();
        await _performance.ResetAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task It_joins_the_catalog_when_its_summaries_are_built_and_running_it_again_changes_nothing()
    {
        await FillAsync();
        (await Should.ThrowAsync<TimeoutException>(() => RegisterAsync())).Message.ShouldContain("summaries");
        (await CatalogAsync()).ShouldBeNull();

        await SalesRows.RefreshAsync(_performance, TimeProvider.System);
        await RegisterAsync();
        var registered = await CatalogAsync();
        await RegisterAsync();

        registered.ShouldBe(new(BigDataBistro.TenantId, "Big Data Bistro", true, "big-data-bistro.demo.localhost",
            DatabaseKeys.Performance, PlacementTier.Dedicated, PlacementState.ReadOnly));
        (await CatalogAsync()).ShouldBe(registered);
        await using var services = PlacedTenants.Services(sql, _performance);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(BigDataBistro.TenantId);
        (await scope.ServiceProvider.GetRequiredService<DemoDbContext>().Orders.CountAsync(Ct)).ShouldBe(Orders);
    }

    [Fact]
    public async Task Its_one_persona_is_an_analyst_with_a_role_of_the_restaurants_own()
    {
        await FillAsync();
        await SalesRows.RefreshAsync(_performance, TimeProvider.System);
        await RegisterAsync();
        await using var api = PlacedTenants.Api(sql, _performance);
        using var browser = SignInRows.Browser(api, "big-data-bistro.demo.localhost");

        using var owner = await browser.PostAsync("/api/auth/demo/owner", null, Ct);
        using var analyst = await browser.PostAsync("/api/auth/demo/analyst", null, Ct);
        var me = await browser.GetFromJsonAsync<JsonElement>("/api/backoffice/me", Ct);

        owner.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        analyst.StatusCode.ShouldBe(HttpStatusCode.OK);
        me.GetProperty("role").GetProperty("name").GetString().ShouldBe("Analyst");
        me.GetProperty("permissions").EnumerateArray().Select(permission => permission.GetString()).ShouldBe(["performance.run", "reports.read"]);
        me.GetProperty("demo").GetProperty("personas").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task Filling_it_again_writes_nothing()
    {
        var first = await FillAsync();

        var again = await FillAsync();

        first.ShouldNotBeNull().Orders.ShouldBe(Orders);
        again.ShouldBeNull();
        await using var services = _performance.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<DemoDbContext>().Orders.IgnoreTenantFilter().CountAsync(Ct)).ShouldBe(Orders);
    }

    [Fact]
    public async Task Another_number_of_orders_than_it_has_is_refused()
    {
        await FillAsync();

        (await Should.ThrowAsync<InvalidOperationException>(() => FillAsync(Orders + 1))).Message.ShouldContain($"{Orders} of {Orders + 1}");
    }

    [Fact]
    public async Task No_orders_at_all_is_a_mistake()
    {
        await Should.ThrowAsync<InvalidOperationException>(() => FillAsync(0));
    }

    [Fact]
    public async Task Another_restaurant_with_its_slug_keeps_it()
    {
        await TenantRows.AddPlacedTenantAsync(sql, "big-data-bistro");
        await FillAsync();
        await SalesRows.RefreshAsync(_performance, TimeProvider.System);

        (await Should.ThrowAsync<InvalidOperationException>(() => RegisterAsync())).Message.ShouldContain("big-data-bistro");
    }

    private async Task<VolumeTotals?> FillAsync(int orders = Orders)
    {
        await using var services = SeedRows.Services(_performance, DbLogin.TenantApi,
        [
            new("Seed:BaseDomain", "demo.localhost"),
            new("Volume:Orders", $"{orders}"),
            new("Volume:Days", "30"),
        ]);
        return await services.GetRequiredService<OrderVolumeSeeder>().RunAsync(Ct);
    }

    private async Task RegisterAsync()
    {
        await using var services = SeedRows.Services(sql, DbLogin.TenantApi,
        [
            new("ConnectionStrings:DemoPerformance", _performance.ConnectionStringFor(DbLogin.TenantApi)),
            new("ConnectionStrings:DemoPerformancePlatform", _performance.ConnectionStringFor(DbLogin.PlatformApi)),
            new("Seed:BaseDomain", "demo.localhost"),
            new("Volume:Register", "true"),
            new("Volume:RegisterWithin", "00:00:00"),
        ]);
        await services.GetRequiredService<VolumeRegistration>().RunAsync(Ct);
    }

    private async Task<CatalogRow?> CatalogAsync()
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        return await (
            from tenant in db.Tenants
            join host in db.TenantHosts on tenant.Id equals host.TenantId
            join placement in db.TenantPlacements on tenant.Id equals placement.TenantId
            where tenant.Slug == "big-data-bistro"
            select new CatalogRow(tenant.Id, tenant.Name, tenant.IsSeeded, host.Host, placement.DatabaseKey, placement.Tier, placement.State))
            .SingleOrDefaultAsync(Ct);
    }

    private sealed record CatalogRow(Guid Id, string Name, bool IsSeeded, string Host, string DatabaseKey, PlacementTier Tier, PlacementState State);
}
