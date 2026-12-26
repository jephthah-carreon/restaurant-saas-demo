using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Data;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Access;
using Demo.Platform.Devices;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Access;

/// <summary>D6.4: a store-scoped member sees and changes only their stores' rows, and tenant-wide changes need every store.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class StoreScopeTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Stores = "/api/backoffice/test/stores";

    private readonly string _host = $"scope-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private Guid _tenant;
    private Guid _chicago;
    private Guid _boston;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "scope");
        await TenantRows.AddHostAsync(sql, _tenant, _host);
        _chicago = await AddStoreAsync("chicago");
        _boston = await AddStoreAsync("boston");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task A_store_scoped_member_sees_only_their_stores()
    {
        using var member = await MemberAsync(stores: [_chicago]);

        (await SlugsAsync(member)).ShouldBe(["chicago"]);
    }

    [Fact]
    public async Task An_all_stores_member_sees_every_store()
    {
        using var member = await MemberAsync(stores: null);

        (await SlugsAsync(member)).ShouldBe(["boston", "chicago"]);
    }

    [Fact]
    public async Task A_member_without_stores_sees_none()
    {
        using var member = await MemberAsync(stores: []);

        (await SlugsAsync(member)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_store_outside_the_scope_is_404_to_read_and_to_change()
    {
        using var member = await MemberAsync(stores: [_chicago]);

        using var read = await member.GetAsync($"{Stores}/{_boston}", TestContext.Current.CancellationToken);
        using var change = await member.PutAsync($"{Stores}/{_boston}", null, TestContext.Current.CancellationToken);
        using var ownRead = await member.GetAsync($"{Stores}/{_chicago}", TestContext.Current.CancellationToken);
        using var ownChange = await member.PutAsync($"{Stores}/{_chicago}", null, TestContext.Current.CancellationToken);

        read.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        change.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        ownRead.StatusCode.ShouldBe(HttpStatusCode.OK);
        ownChange.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await StoreNameAsync(_boston)).ShouldBe("boston");
        (await StoreNameAsync(_chicago)).ShouldBe("chicago renamed");
    }

    [Fact]
    public async Task A_tenant_wide_change_needs_every_store()
    {
        using var scoped = await MemberAsync(stores: [_chicago]);
        using var everywhere = await MemberAsync(stores: null);

        using var refused = await scoped.PutAsync("/api/backoffice/test/tenant-wide", null, TestContext.Current.CancellationToken);
        using var allowed = await everywhere.PutAsync("/api/backoffice/test/tenant-wide", null, TestContext.Current.CancellationToken);

        refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await refused.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken))
            .GetProperty("code").GetString().ShouldBe("permission.all_stores_required");
        allowed.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Security_settings_can_be_read_but_not_changed_by_a_store_scoped_member()
    {
        using var scoped = await MemberAsync(stores: [_chicago], Permissions.Settings.Read, Permissions.Settings.Write);

        using var read = await scoped.GetAsync("/api/backoffice/settings/security", TestContext.Current.CancellationToken);
        using var change = await scoped.PutAsJsonAsync(
            "/api/backoffice/settings/security", new { requireStaffMfa = true }, TestContext.Current.CancellationToken);

        read.StatusCode.ShouldBe(HttpStatusCode.OK);
        var settings = await read.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        settings.GetProperty("canChange").GetBoolean().ShouldBeFalse();
        settings.GetProperty("readOnlyReason").GetString().ShouldNotBeNullOrWhiteSpace();
        change.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await change.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken))
            .GetProperty("code").GetString().ShouldBe("permission.all_stores_required");
    }

    [Fact]
    public async Task A_save_refuses_rows_outside_the_scope_even_when_the_filter_is_bypassed()
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);

        await using (var adding = Scoped(services, StoreScope.Only(_chicago)))
        {
            var db = adding.ServiceProvider.GetRequiredService<DemoDbContext>();
            db.Stores.Add(new Store { Slug = "denver", Name = "denver", TimeZone = "America/Denver", TaxMarket = Market.US });
            await Should.ThrowAsync<StoreScopeWriteException>(() => db.SaveChangesAsync(TestContext.Current.CancellationToken));
        }

        await using (var changing = Scoped(services, StoreScope.Only(_chicago)))
        {
            var db = changing.ServiceProvider.GetRequiredService<DemoDbContext>();
            var boston = await db.Stores.IgnoreQueryFilters([QueryFilters.StoreScope])
                .SingleAsync(store => store.Id == _boston, TestContext.Current.CancellationToken);
            boston.Name = "taken";
            await Should.ThrowAsync<StoreScopeWriteException>(() => db.SaveChangesAsync(TestContext.Current.CancellationToken));
        }

        await using (var archiving = Scoped(services, StoreScope.Only(_chicago)))
        {
            var db = archiving.ServiceProvider.GetRequiredService<DemoDbContext>();
            var chicago = await db.Stores.SingleAsync(store => store.Id == _chicago, TestContext.Current.CancellationToken);
            db.Stores.Remove(chicago);
            await Should.ThrowAsync<StoreScopeWriteException>(() => db.SaveChangesAsync(TestContext.Current.CancellationToken));
        }

        await using (var everywhere = Scoped(services, StoreScope.All))
        {
            var db = everywhere.ServiceProvider.GetRequiredService<DemoDbContext>();
            db.Stores.Add(new Store { Slug = "denver", Name = "denver", TimeZone = "America/Denver", TaxMarket = Market.US });
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        (await StoreNameAsync(_boston)).ShouldBe("boston");
    }

    [Fact]
    public void Every_table_that_points_at_a_store_is_store_owned_and_filtered()
    {
        using var scope = sql.Api.Services.CreateScope();
        var model = scope.ServiceProvider.GetRequiredService<DemoDbContext>().Model;

        var storeColumns = model.GetEntityTypes()
            .Where(entity => entity.ClrType != typeof(MembershipStore) && entity.ClrType != typeof(Store)
                && (entity.FindProperty(nameof(IStoreOwned.StoreId)) is not null
                    || entity.GetForeignKeys().Any(key => key.PrincipalEntityType.ClrType == typeof(Store))))
            .ToList();

        storeColumns.ShouldAllBe(entity => typeof(IStoreOwned).IsAssignableFrom(entity.ClrType));
        storeColumns.Append(model.FindEntityType(typeof(Store))!)
            .ShouldAllBe(entity => entity.FindDeclaredQueryFilter(QueryFilters.StoreScope) != null);
    }

    [Fact]
    public async Task A_save_refuses_what_belongs_to_a_store_outside_the_scope()
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);

        await using (var adding = Scoped(services, StoreScope.Only(_chicago)))
        {
            var db = adding.ServiceProvider.GetRequiredService<DemoDbContext>();
            db.Devices.Add(new Device { StoreId = _boston, Type = DeviceType.Pos, Name = "till" });
            await Should.ThrowAsync<StoreScopeWriteException>(() => db.SaveChangesAsync(TestContext.Current.CancellationToken));
        }

        await using (var setup = Scoped(services, StoreScope.All))
        {
            var db = setup.ServiceProvider.GetRequiredService<DemoDbContext>();
            db.Devices.Add(new Device { StoreId = _boston, Type = DeviceType.Pos, Name = "till" });
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var changing = Scoped(services, StoreScope.Only(_chicago));
        var scoped = changing.ServiceProvider.GetRequiredService<DemoDbContext>();
        var till = await scoped.Devices.IgnoreQueryFilters([QueryFilters.StoreScope]).SingleAsync(TestContext.Current.CancellationToken);
        till.Name = "taken";
        await Should.ThrowAsync<StoreScopeWriteException>(() => scoped.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    private AsyncServiceScope Scoped(IServiceProvider services, StoreScope stores)
    {
        var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);
        scope.ServiceProvider.GetRequiredService<StoreScopeContext>().Use(stores);
        return scope;
    }

    private async Task<HttpClient> MemberAsync(Guid[]? stores, params string[] keys)
    {
        var email = SignInRows.NewEmail("scope");
        var userId = await SignInRows.AddAccountAsync(sql, email, _password);
        var membershipId = await SignInRows.AddMemberWithRoleAsync(sql, _tenant, userId, null, keys);
        if (stores is not null)
        {
            await InTenantAsync(async db =>
            {
                var membership = await db.Memberships.SingleAsync(row => row.Id == membershipId, TestContext.Current.CancellationToken);
                membership.AllStores = false;
                db.MembershipStores.AddRange(stores.Select(id => new MembershipStore { MembershipId = membershipId, StoreId = id }));
                await db.SaveChangesAsync(TestContext.Current.CancellationToken);
                return 0;
            });
        }

        var browser = SignInRows.Browser(sql.Api, _host);
        await SignInRows.SignedInAsync(browser, email, _password);
        return browser;
    }

    private static async Task<List<string>> SlugsAsync(HttpClient member) =>
        (await member.GetFromJsonAsync<List<string>>(Stores, TestContext.Current.CancellationToken))!;

    private Task<string> StoreNameAsync(Guid id) =>
        InTenantAsync(db => db.Stores.Where(store => store.Id == id).Select(store => store.Name).SingleAsync(TestContext.Current.CancellationToken));

    private Task<Guid> AddStoreAsync(string slug) => InTenantAsync(async db =>
    {
        var store = new Store { Slug = slug, Name = slug, TimeZone = "America/Chicago", TaxMarket = Market.US };
        db.Stores.Add(store);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return store.Id;
    });

    private async Task<T> InTenantAsync<T>(Func<DemoDbContext, Task<T>> work)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);
        return await work(scope.ServiceProvider.GetRequiredService<DemoDbContext>());
    }
}
