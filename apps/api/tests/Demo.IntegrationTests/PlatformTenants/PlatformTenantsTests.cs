using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Data;
using Demo.Data.Menus;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Checkout;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.Ordering;
using Demo.IntegrationTests.PlatformAuth;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Access;
using Demo.Platform.Audit;
using Demo.Platform.Errors;
using Demo.Platform.Menus;
using Demo.Platform.Taxes;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.PlatformTenants;

/// <summary>
/// Tenants as an account in the admin app (D1.2g): create, edit, suspend, reactivate and soft delete, with ETags (D5.2),
/// step-up for suspend and delete (D7.3 (3)), the demo's own tenants protected (D1.2m), and every change audited.
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class PlatformTenantsTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Tenants = "/api/platform/tenants";

    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    private readonly string _password = SignInRows.NewPassword();
    private WebApplicationFactory<Program> _api = null!;
    private HttpClient _admin = null!;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _api = sql.Api.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Demo:Enabled", "true");
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(_time));
        });
        var email = SignInRows.NewEmail("staff");
        var staff = await PlatformRows.AddStaffAsync(sql, email, _password);
        var (key, _) = await PlatformRows.AddMfaAsync(sql, staff);
        _admin = PlatformRows.Browser(_api);
        await PlatformRows.SignedInAsync(_admin, email, _password, SignInRows.CodeFor(key, _time.GetUtcNow()));
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _api.DisposeAsync();
    }

    [Fact]
    public async Task Creating_a_tenant_adds_its_host_and_placement_and_serves_it()
    {
        using var created = await CreateAsync("harbor-north");

        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var body = await BodyAsync(created);
        var id = body.GetProperty("id").GetGuid();
        created.Headers.Location!.ToString().ShouldBe($"{Tenants}/{id}");
        created.Headers.ETag!.ToString().ShouldBe(body.GetProperty("etag").GetString());
        body.GetProperty("timeZone").GetString().ShouldBe("America/New_York");
        body.GetProperty("status").GetString().ShouldBe("active");
        var host = body.GetProperty("hosts")[0];
        host.GetProperty("host").GetString().ShouldBe("harbor-north.demo.localhost");
        host.GetProperty("isPrimary").GetBoolean().ShouldBeTrue();
        await using (var services = sql.CreateServices(TimeProvider.System, login: DbLogin.PlatformApi))
        {
            await using var scope = services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
            (await db.TenantPlacements.SingleAsync(row => row.TenantId == id, TestContext.Current.CancellationToken)).DatabaseKey.ShouldBe("main");
        }

        (await StatusOnHostAsync("harbor-north.demo.localhost")).ShouldNotBe(HttpStatusCode.NotFound);
        var entry = (await EntriesAsync(id)).ShouldHaveSingleItem();
        entry.Action.ShouldBe("tenant.created");
        JsonDocument.Parse(entry.Changes!).RootElement.GetProperty("slug").GetString().ShouldBe("harbor-north");
    }

    [Fact]
    public async Task A_created_tenant_has_its_system_roles()
    {
        var id = (await BodyAsync(await CreateAsync("harbor-roles"))).GetProperty("id").GetGuid();

        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        var keys = await scope.ServiceProvider.GetRequiredService<DemoDbContext>().Roles.IgnoreTenantFilter()
            .Where(role => role.TenantId == id && role.IsSystem)
            .Select(role => role.SystemKey)
            .ToListAsync(TestContext.Current.CancellationToken);
        keys.ShouldBe(SystemRoles.All.Select(definition => (string?)definition.Key), ignoreOrder: true);
    }

    [Fact]
    public async Task A_created_tenant_has_a_main_menu_and_tax_categories()
    {
        var id = (await BodyAsync(await CreateAsync("harbor-menu"))).GetProperty("id").GetGuid();

        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        (await db.Menus.IgnoreTenantFilter().SingleAsync(menu => menu.TenantId == id, TestContext.Current.CancellationToken)).Name.ShouldBe("Main");
        (await db.TaxCategories.IgnoreTenantFilter().CountAsync(category => category.TenantId == id, TestContext.Current.CancellationToken)).ShouldBe(3);
    }

    [Theory]
    [InlineData("ab", "Harbor", "US", "USD", "America/New_York", "Slug")]
    [InlineData("admin", "Harbor", "US", "USD", "America/New_York", "Slug")]
    [InlineData("demo-07", "Harbor", "US", "USD", "America/New_York", "Slug")]
    [InlineData("harbor-x", "  ", "US", "USD", "America/New_York", "Name")]
    [InlineData("harbor-x", "Harbor", "US", "AUD", "America/New_York", "Currency")]
    [InlineData("harbor-x", "Harbor", "AU", "USD", "Australia/Sydney", "Currency")]
    [InlineData("harbor-x", "Harbor", "US", "USD", "Eastern Standard Time", "TimeZone")]
    public async Task Creating_refuses_a_field_outside_the_rules(string slug, string name, string market, string currency, string timeZone, string field)
    {
        using var created = await _admin.PostAsJsonAsync(Tenants, new { slug, name, market, currency, timeZone }, TestContext.Current.CancellationToken);

        created.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await BodyAsync(created);
        problem.GetProperty("code").GetString().ShouldBe(ErrorCatalogue.ValidationFailed.Code);
        problem.GetProperty("errors").TryGetProperty(field, out _).ShouldBeTrue();
        (await EntriesAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_slug_stays_taken_after_its_tenant_is_deleted()
    {
        var tenant = await BodyAsync(await CreateAsync("harbor-gone"));
        using (var deleted = await DeleteAsync(tenant))
        {
            deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        using var again = await CreateAsync("harbor-gone");

        await ProblemResponse.ShouldBeAsync(again, HttpStatusCode.Conflict, ErrorCatalogue.TenantSlugTaken.Code);
    }

    [Fact]
    public async Task A_demo_admin_cannot_create_a_tenant()
    {
        using var demo = PlatformRows.Browser(_api);
        using var signIn = await demo.PostAsync("/api/platform/auth/demo", null, TestContext.Current.CancellationToken);

        using var created = await demo.PostAsJsonAsync(Tenants, Create("harbor-demo"), TestContext.Current.CancellationToken);

        await ProblemResponse.ShouldBeAsync(created, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked.Code);
    }

    [Fact]
    public async Task A_demo_admin_cannot_change_a_restaurant_that_staff_made()
    {
        var tenant = await BodyAsync(await CreateAsync("harbor-staff"));
        var path = $"{Tenants}/{tenant.GetProperty("id").GetGuid()}";
        var etag = tenant.GetProperty("etag").GetString()!;
        using var demo = PlatformRows.Browser(_api);
        using var signIn = await demo.PostAsync("/api/platform/auth/demo", null, TestContext.Current.CancellationToken);

        foreach (var (method, action) in new[] { (HttpMethod.Put, ""), (HttpMethod.Post, "/suspend"), (HttpMethod.Post, "/reactivate"), (HttpMethod.Delete, "") })
        {
            using var request = new HttpRequestMessage(method, path + action);
            request.Headers.TryAddWithoutValidation("If-Match", etag);
            if (method == HttpMethod.Put)
            {
                request.Content = JsonContent.Create(new { name = "Taken", market = "US", currency = "USD", timeZone = "America/New_York" });
            }

            using var refused = await demo.SendAsync(request, TestContext.Current.CancellationToken);

            await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked.Code);
        }

        (await BodyAsync(await _admin.GetAsync(path, TestContext.Current.CancellationToken))).GetProperty("etag").GetString().ShouldBe(etag);
    }

    [Fact]
    public async Task Editing_needs_the_version_read_and_records_what_changed()
    {
        var tenant = await BodyAsync(await CreateAsync("harbor-edit"));
        var path = $"{Tenants}/{tenant.GetProperty("id").GetGuid()}";
        var change = new { name = "Harbor Edit", market = "AU", currency = "NZD", timeZone = "Pacific/Auckland" };

        using var missing = await _admin.PutAsJsonAsync(path, change, TestContext.Current.CancellationToken);
        using var wildcard = await SendAsync(HttpMethod.Put, path, "*", change);
        using var saved = await SendAsync(HttpMethod.Put, path, tenant.GetProperty("etag").GetString()!, change);
        using var stale = await SendAsync(HttpMethod.Put, path, tenant.GetProperty("etag").GetString()!, change with { });

        await ProblemResponse.ShouldBeAsync(missing, HttpStatusCode.PreconditionRequired, ErrorCatalogue.PreconditionRequired.Code);
        await ProblemResponse.ShouldBeAsync(wildcard, HttpStatusCode.PreconditionRequired, ErrorCatalogue.PreconditionRequired.Code);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await BodyAsync(saved);
        body.GetProperty("currency").GetString().ShouldBe("NZD");
        body.GetProperty("etag").GetString().ShouldNotBe(tenant.GetProperty("etag").GetString());
        saved.Headers.ETag!.ToString().ShouldBe(body.GetProperty("etag").GetString());
        await ProblemResponse.ShouldBeAsync(stale, HttpStatusCode.PreconditionFailed, ErrorCatalogue.PreconditionFailed.Code);
        var updated = (await EntriesAsync(tenant.GetProperty("id").GetGuid())).Last();
        updated.Action.ShouldBe("tenant.updated");
        var changes = JsonDocument.Parse(updated.Changes!).RootElement.GetProperty("changes");
        changes.GetProperty("currency").GetProperty("from").GetString().ShouldBe("USD");
        changes.GetProperty("currency").GetProperty("to").GetString().ShouldBe("NZD");
        changes.TryGetProperty("timeZone", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task A_tenants_currency_stays_while_its_menu_has_prices()
    {
        var tenant = await BodyAsync(await CreateAsync("harbor-priced"));
        var id = tenant.GetProperty("id").GetGuid();
        await using var services = sql.CreateServices(TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(id);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var taxCategoryId = await db.TaxCategories.Select(category => category.Id).FirstAsync(TestContext.Current.CancellationToken);
        var item = db.MenuItems.Add(new MenuItem { Name = "Chowder", BasePrice = 8.5m, TaxCategoryId = taxCategoryId }).Entity;
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        var etag = tenant.GetProperty("etag").GetString()!;
        var change = new { name = "Harbor", market = "AU", currency = "AUD", timeZone = "Australia/Sydney" };

        using var refused = await SendAsync(HttpMethod.Put, $"{Tenants}/{id}", etag, change);
        item.ArchivedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        using var allowed = await SendAsync(HttpMethod.Put, $"{Tenants}/{id}", etag, change);

        await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.Conflict, ErrorCatalogue.TenantCurrencyInUse.Code);
        allowed.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_tenants_currency_stays_while_a_store_has_its_own_price_for_something_free()
    {
        var tenant = await BodyAsync(await CreateAsync("harbor-store-priced"));
        var id = tenant.GetProperty("id").GetGuid();
        await TenantRows.AddStoreAsync(sql, id, "pier");
        await using var services = sql.CreateServices(TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(id);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var storeId = await db.Stores.Where(store => store.Slug == "pier").Select(store => store.Id).SingleAsync(TestContext.Current.CancellationToken);
        var taxCategoryId = await db.TaxCategories.Select(category => category.Id).FirstAsync(TestContext.Current.CancellationToken);
        var item = db.MenuItems.Add(new MenuItem { Name = "Water", BasePrice = 0m, TaxCategoryId = taxCategoryId }).Entity;
        var group = db.ModifierGroups.Add(new ModifierGroup { Name = "Ice" }).Entity;
        var option = db.ModifierOptions.Add(new ModifierOption { ModifierGroupId = group.Id, Name = "Crushed" }).Entity;
        var itemPrice = db.StoreMenuItems.Add(new StoreMenuItem { StoreId = storeId, MenuItemId = item.Id, Price = 1m }).Entity;
        var optionPrice = db.StoreModifierOptions.Add(new StoreModifierOption { StoreId = storeId, ModifierOptionId = option.Id }).Entity;
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        var etag = tenant.GetProperty("etag").GetString()!;
        var change = new { name = "Harbor", market = "AU", currency = "AUD", timeZone = "Australia/Sydney" };

        using var itemPriced = await SendAsync(HttpMethod.Put, $"{Tenants}/{id}", etag, change);
        (itemPrice.Price, optionPrice.PriceDelta) = (null, 1m);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        using var optionPriced = await SendAsync(HttpMethod.Put, $"{Tenants}/{id}", etag, change);
        option.ArchivedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        using var allowed = await SendAsync(HttpMethod.Put, $"{Tenants}/{id}", etag, change);

        await ProblemResponse.ShouldBeAsync(itemPriced, HttpStatusCode.Conflict, ErrorCatalogue.TenantCurrencyInUse.Code);
        await ProblemResponse.ShouldBeAsync(optionPriced, HttpStatusCode.Conflict, ErrorCatalogue.TenantCurrencyInUse.Code);
        allowed.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_tenants_currency_stays_once_a_store_has_taxes()
    {
        var tenant = await BodyAsync(await CreateAsync("harbor-taxed"));
        var id = tenant.GetProperty("id").GetGuid();
        await TenantRows.AddStoreAsync(sql, id, "pier");
        await using var services = sql.CreateServices(TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(id);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        db.TaxProfiles.Add(TaxPresets.Chicago.ProfileFor(await db.Stores.Select(store => store.Id).SingleAsync(TestContext.Current.CancellationToken)));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        using var refused = await SendAsync(
            HttpMethod.Put, $"{Tenants}/{id}", tenant.GetProperty("etag").GetString()!, new { name = "Harbor", market = "AU", currency = "AUD", timeZone = "Australia/Sydney" });

        await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.Conflict, ErrorCatalogue.TenantCurrencyInUse.Code);
    }

    [Theory]
    [InlineData(null, 500, null, true)]
    [InlineData(10, null, 3000, true)]
    [InlineData(10, null, null, false)]
    public async Task A_tenants_currency_stays_while_a_promo_code_has_amounts_in_it(int? percent, int? amount, int? minimum, bool stays)
    {
        var tenant = await BodyAsync(await CreateAsync("harbor-codes"));
        var id = tenant.GetProperty("id").GetGuid();
        await using var services = sql.CreateServices(TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(id);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        db.PromoCodes.Add(new() { Code = "SPRING", Percent = percent, AmountMinor = amount, MinimumMinor = minimum, Currency = "USD" });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        using var response = await SendAsync(
            HttpMethod.Put, $"{Tenants}/{id}", tenant.GetProperty("etag").GetString()!, new { name = "Harbor", market = "AU", currency = "AUD", timeZone = "Australia/Sydney" });

        response.StatusCode.ShouldBe(stays ? HttpStatusCode.Conflict : HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("fee")]
    [InlineData("order")]
    public async Task A_tenants_currency_stays_while_a_store_has_a_delivery_fee_or_once_it_has_an_order(string scenario)
    {
        var tenant = await BodyAsync(await CreateAsync($"harbor-{scenario}"));
        var id = tenant.GetProperty("id").GetGuid();
        await using var services = sql.CreateServices(TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(id);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        await OrderableStore.AddAsync(db);
        var item = await db.MenuItems.AsTracking().SingleAsync(TestContext.Current.CancellationToken);
        if (scenario == "order")
        {
            await AddOrderAsync(db);
            (await db.StorePaymentSettings.AsTracking().SingleAsync(TestContext.Current.CancellationToken)).DeliveryFeeMinor = 0;
        }

        // Nothing else holds the currency.
        item.ArchivedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        await db.TaxComponents.ExecuteDeleteAsync(TestContext.Current.CancellationToken);
        await db.TaxProfiles.ExecuteDeleteAsync(TestContext.Current.CancellationToken);

        using var refused = await SendAsync(
            HttpMethod.Put, $"{Tenants}/{id}", tenant.GetProperty("etag").GetString()!, new { name = "Harbor", market = "AU", currency = "AUD", timeZone = "Australia/Sydney" });

        await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.Conflict, ErrorCatalogue.TenantCurrencyInUse.Code);
        (await GetAsync(id)).GetProperty("currency").GetString().ShouldBe("USD");

        static async Task AddOrderAsync(DemoDbContext db)
        {
            var group = db.ModifierGroups.Add(new ModifierGroup { Name = "Side" }).Entity;
            db.ModifierOptions.Add(new ModifierOption { ModifierGroupId = group.Id, Name = "Onion rings" });
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            var store = await db.Stores.Select(row => row.Id).SingleAsync(TestContext.Current.CancellationToken);
            db.Orders.Add(StaffOrderTests.PaidOrder(store, await StaffOrderTests.MenuAsync(db), 1));
        }
    }

    [Fact]
    public async Task Stores_follow_a_new_currency_to_its_tax_market()
    {
        var tenant = await BodyAsync(await CreateAsync("harbor-moves"));
        var id = tenant.GetProperty("id").GetGuid();
        await TenantRows.AddStoreAsync(sql, id, "pier");
        _time.Advance(TimeSpan.FromMinutes(5));

        using var moved = await SendAsync(
            HttpMethod.Put, $"{Tenants}/{id}", tenant.GetProperty("etag").GetString()!, new { name = "Harbor", market = "AU", currency = "AUD", timeZone = "Australia/Sydney" });

        moved.StatusCode.ShouldBe(HttpStatusCode.OK);
        await using var services = sql.CreateServices(TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(id);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        (await db.Stores.Select(store => store.TaxMarket).SingleAsync(TestContext.Current.CancellationToken)).ShouldBe(Market.AU);
        var store = await db.Stores.SingleAsync(TestContext.Current.CancellationToken);
        store.UpdatedAtUtc.ShouldBeGreaterThan(store.CreatedAtUtc);
        (await db.AuditLog.CountAsync(
            entry => entry.TenantId == id && entry.Action == "store.updated" && entry.EntityKey == store.Id.ToString(), TestContext.Current.CancellationToken)).ShouldBe(1);
    }

    [Fact]
    public async Task A_currency_whose_stores_cannot_follow_is_not_saved()
    {
        var tenant = await BodyAsync(await CreateAsync("harbor-stuck"));
        var id = tenant.GetProperty("id").GetGuid();
        await TenantRows.AddStoreAsync(sql, id, "pier");
        await using var connection = await sql.OpenAsync();
        await ExecuteAsync($"ALTER TABLE app.Store WITH NOCHECK ADD CONSTRAINT CK_Test_Stuck CHECK (TenantId <> '{id}' OR TaxMarket = 'US')");
        try
        {
            using var failed = await SendAsync(
                HttpMethod.Put, $"{Tenants}/{id}", tenant.GetProperty("etag").GetString()!, new { name = "Harbor", market = "AU", currency = "AUD", timeZone = "Australia/Sydney" });

            failed.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
            (await GetAsync(id)).GetProperty("currency").GetString().ShouldBe("USD");
        }
        finally
        {
            await ExecuteAsync("ALTER TABLE app.Store DROP CONSTRAINT CK_Test_Stuck");
        }

        async Task ExecuteAsync(string statement)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = statement;
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task A_currency_change_and_the_owners_save_do_not_block_each_other()
    {
        var tenant = await BodyAsync(await CreateAsync("harbor-busy"));
        var id = tenant.GetProperty("id").GetGuid();
        await TenantRows.AddStoreAsync(sql, id, "pier");
        await using var services = sql.CreateServices(TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(id);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
        var store = await db.Stores.Select(row => row.Id).SingleAsync(TestContext.Current.CancellationToken);
        db.StoreOpeningPeriods.Add(Period(DayOfWeek.Monday));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var change = SendAsync(
            HttpMethod.Put, $"{Tenants}/{id}", tenant.GetProperty("etag").GetString()!, new { name = "Harbor", market = "AU", currency = "AUD", timeZone = "Australia/Sydney" });
        (await Task.WhenAny(change, Task.Delay(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken))).ShouldNotBe(change);
        db.StoreOpeningPeriods.Add(Period(DayOfWeek.Tuesday));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        await transaction.CommitAsync(TestContext.Current.CancellationToken);

        using var changed = await change;
        changed.StatusCode.ShouldBe(HttpStatusCode.OK);

        StoreOpeningPeriod Period(DayOfWeek day) => new() { StoreId = store, Day = day, OpensAt = new(9, 0), ClosesAt = new(17, 0) };
    }

    [Fact]
    public async Task Saving_a_restaurant_unchanged_during_its_currency_change_leaves_the_stores_moved()
    {
        var tenant = await BodyAsync(await CreateAsync("harbor-late"));
        var id = tenant.GetProperty("id").GetGuid();
        await TenantRows.AddStoreAsync(sql, id, "pier");
        await using var own = sql.CreateServices(TimeProvider.System);
        await using var ownScope = own.CreateAsyncScope();
        ownScope.ServiceProvider.GetRequiredService<TenantContext>().Use(id);
        var ownDb = ownScope.ServiceProvider.GetRequiredService<DemoDbContext>();
        await using var platform = sql.CreateServices(TimeProvider.System, login: DbLogin.PlatformApi);
        await using var scope = platform.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await db.LockPlatformAuditChainUntilCommitAsync(TestContext.Current.CancellationToken);
        await ownDb.Stores.ExecuteUpdateAsync(set => set.SetProperty(row => row.TaxMarket, Market.AU), TestContext.Current.CancellationToken);
        await db.Tenants.Where(row => row.Id == id).ExecuteUpdateAsync(
            set => set.SetProperty(row => row.Market, Market.AU).SetProperty(row => row.Currency, "AUD"), TestContext.Current.CancellationToken);

        var late = SendAsync(
            HttpMethod.Put, $"{Tenants}/{id}", tenant.GetProperty("etag").GetString()!,
            new { name = tenant.GetProperty("name").GetString(), market = "US", currency = "USD", timeZone = tenant.GetProperty("timeZone").GetString() });
        (await Task.WhenAny(late, Task.Delay(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken))).ShouldNotBe(late);
        await transaction.CommitAsync(TestContext.Current.CancellationToken);

        using var refused = await late;
        await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.PreconditionFailed, ErrorCatalogue.PreconditionFailed.Code);
        (await ownDb.Stores.Select(row => row.TaxMarket).SingleAsync(TestContext.Current.CancellationToken)).ShouldBe(Market.AU);
    }

    [Fact]
    public async Task A_store_added_while_the_currency_changes_is_refused()
    {
        var id = (await BodyAsync(await CreateAsync("harbor-adds"))).GetProperty("id").GetGuid();
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await db.LockUntilCommitAsync(TenantMenus.LockName(id), TestContext.Current.CancellationToken);

        var add = _admin.PostAsJsonAsync(
            $"{Tenants}/{id}/stores", new { name = "Pier", slug = "pier", timeZone = "America/New_York", taxMarket = "US" }, TestContext.Current.CancellationToken);
        (await Task.WhenAny(add, Task.Delay(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken))).ShouldNotBe(add);
        await db.Tenants.Where(row => row.Id == id).ExecuteUpdateAsync(set => set.SetProperty(row => row.Currency, "AUD"), TestContext.Current.CancellationToken);
        await transaction.CommitAsync(TestContext.Current.CancellationToken);

        using var refused = await add;
        await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.Conflict, ErrorCatalogue.Conflict.Code);
    }

    [Fact]
    public async Task A_seeded_tenant_keeps_its_market_currency_and_status_but_can_be_renamed()
    {
        var tenant = await BodyAsync(await CreateAsync("harbor-seeded"));
        var id = tenant.GetProperty("id").GetGuid();
        await TenantRows.MarkSeededAsync(sql, id);
        tenant = await GetAsync(id);
        var etag = tenant.GetProperty("etag").GetString()!;

        using var market = await SendAsync(HttpMethod.Put, $"{Tenants}/{id}", etag, new { name = "Harbor", market = "AU", currency = "AUD", timeZone = "America/New_York" });
        using var suspend = await _admin.PostAsync($"{Tenants}/{id}/suspend", null, TestContext.Current.CancellationToken);
        using var delete = await DeleteAsync(tenant);
        using var rename = await SendAsync(HttpMethod.Put, $"{Tenants}/{id}", etag, new { name = "Harbor Renamed", market = "US", currency = "USD", timeZone = "America/Chicago" });

        await ProblemResponse.ShouldBeAsync(market, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked.Code);
        await ProblemResponse.ShouldBeAsync(suspend, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked.Code);
        await ProblemResponse.ShouldBeAsync(delete, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked.Code);
        rename.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(rename)).GetProperty("name").GetString().ShouldBe("Harbor Renamed");
    }

    [Fact]
    public async Task Suspending_ends_the_tenants_sessions_and_stops_serving_it_until_reactivated()
    {
        var tenant = await BodyAsync(await CreateAsync("harbor-pause"));
        var id = tenant.GetProperty("id").GetGuid();
        var email = SignInRows.NewEmail("owner");
        await SignInRows.AddMemberAsync(sql, id, await SignInRows.AddAccountAsync(sql, email, _password));
        using var member = SignInRows.Browser(_api, "harbor-pause.demo.localhost");
        await SignInRows.SignedInAsync(member, email, _password);

        using var suspended = await _admin.PostAsync($"{Tenants}/{id}/suspend", null, TestContext.Current.CancellationToken);
        using var whileSuspended = await SignInRows.ListSessionsAsync(member);
        using var again = await _admin.PostAsync($"{Tenants}/{id}/suspend", null, TestContext.Current.CancellationToken);
        using var reactivated = await _admin.PostAsync($"{Tenants}/{id}/reactivate", null, TestContext.Current.CancellationToken);
        using var afterwards = await SignInRows.ListSessionsAsync(member);

        suspended.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(suspended)).GetProperty("status").GetString().ShouldBe("suspended");
        whileSuspended.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        again.StatusCode.ShouldBe(HttpStatusCode.OK);
        reactivated.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(reactivated)).GetProperty("status").GetString().ShouldBe("active");
        afterwards.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await SignInRows.SessionRowsAsync(sql)).ShouldAllBe(row => row.RevokedAtUtc != null);
        (await EntriesAsync(id)).Select(entry => entry.Action)
            .ShouldBe(["tenant.created", "tenant.suspended", "tenant.sessions_ended", "tenant.reactivated"]);
    }

    [Fact]
    public async Task Suspending_and_deleting_need_MFA_in_the_last_5_minutes()
    {
        var tenant = await BodyAsync(await CreateAsync("harbor-stepup"));
        var id = tenant.GetProperty("id").GetGuid();
        _time.Advance(TimeSpan.FromMinutes(6));

        using var suspend = await _admin.PostAsync($"{Tenants}/{id}/suspend", null, TestContext.Current.CancellationToken);
        using var delete = await DeleteAsync(tenant);

        await ProblemResponse.ShouldBeAsync(suspend, HttpStatusCode.Forbidden, ErrorCatalogue.StepUpRequired.Code);
        await ProblemResponse.ShouldBeAsync(delete, HttpStatusCode.Forbidden, ErrorCatalogue.StepUpRequired.Code);
    }

    [Fact]
    public async Task A_deleted_tenant_leaves_the_list_and_is_no_longer_served()
    {
        var tenant = await BodyAsync(await CreateAsync("harbor-delete"));
        var id = tenant.GetProperty("id").GetGuid();
        (await StatusOnHostAsync("harbor-delete.demo.localhost")).ShouldNotBe(HttpStatusCode.NotFound);

        using var missing = await _admin.DeleteAsync($"{Tenants}/{id}", TestContext.Current.CancellationToken);
        using var deleted = await DeleteAsync(tenant);
        using var detail = await _admin.GetAsync($"{Tenants}/{id}", TestContext.Current.CancellationToken);
        var list = await _admin.GetFromJsonAsync<JsonElement>(Tenants, TestContext.Current.CancellationToken);

        await ProblemResponse.ShouldBeAsync(missing, HttpStatusCode.PreconditionRequired, ErrorCatalogue.PreconditionRequired.Code);
        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        detail.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        list.GetProperty("tenants").EnumerateArray().ShouldNotContain(row => row.GetProperty("id").GetGuid() == id);
        (await StatusOnHostAsync("harbor-delete.demo.localhost")).ShouldBe(HttpStatusCode.NotFound);
        (await EntriesAsync(id)).Select(entry => entry.Action).ShouldBe(["tenant.created", "tenant.deleted", "tenant.sessions_ended"]);
    }

    [Fact]
    public async Task A_host_looked_up_before_its_tenant_existed_is_served_once_the_tenant_is_created()
    {
        (await StatusOnHostAsync("harbor-early.demo.localhost")).ShouldBe(HttpStatusCode.NotFound);

        using var created = await CreateAsync("harbor-early");

        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await StatusOnHostAsync("harbor-early.demo.localhost")).ShouldNotBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Editing_refuses_a_field_outside_the_rules()
    {
        var tenant = await BodyAsync(await CreateAsync("harbor-bad-edit"));

        using var saved = await SendAsync(
            HttpMethod.Put,
            $"{Tenants}/{tenant.GetProperty("id").GetGuid()}",
            tenant.GetProperty("etag").GetString()!,
            new { name = "Harbor", market = "us", currency = "NZD", timeZone = "Not/AZone" });

        saved.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var errors = (await BodyAsync(saved)).GetProperty("errors");
        errors.TryGetProperty("Currency", out _).ShouldBeTrue();
        errors.TryGetProperty("TimeZone", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task Deleting_with_a_stale_version_is_refused()
    {
        var tenant = await BodyAsync(await CreateAsync("harbor-stale"));
        var id = tenant.GetProperty("id").GetGuid();
        using (var renamed = await SendAsync(HttpMethod.Put, $"{Tenants}/{id}", tenant.GetProperty("etag").GetString()!, new { name = "Harbor Stale", market = "us", currency = "USD", timeZone = "America/New_York" }))
        {
            renamed.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        using var deleted = await DeleteAsync(tenant);

        await ProblemResponse.ShouldBeAsync(deleted, HttpStatusCode.PreconditionFailed, ErrorCatalogue.PreconditionFailed.Code);
        (await GetAsync(id)).GetProperty("status").GetString().ShouldBe("active");
    }

    [Fact]
    public async Task Changing_a_deleted_or_unknown_tenant_answers_404()
    {
        var tenant = await BodyAsync(await CreateAsync("harbor-gone-404"));
        var etag = tenant.GetProperty("etag").GetString()!;
        var change = new { name = "Harbor", market = "us", currency = "USD", timeZone = "America/New_York" };
        using (var deleted = await DeleteAsync(tenant))
        {
            deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        foreach (var id in new[] { tenant.GetProperty("id").GetGuid(), Guid.NewGuid() })
        {
            using var put = await SendAsync(HttpMethod.Put, $"{Tenants}/{id}", etag, change);
            using var suspend = await _admin.PostAsync($"{Tenants}/{id}/suspend", null, TestContext.Current.CancellationToken);
            using var reactivate = await _admin.PostAsync($"{Tenants}/{id}/reactivate", null, TestContext.Current.CancellationToken);
            using var delete = await SendAsync(HttpMethod.Delete, $"{Tenants}/{id}", etag);

            await ProblemResponse.ShouldBeAsync(put, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
            await ProblemResponse.ShouldBeAsync(suspend, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
            await ProblemResponse.ShouldBeAsync(reactivate, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
            await ProblemResponse.ShouldBeAsync(delete, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
        }
    }

    [Fact]
    public async Task The_list_carries_each_tenants_version()
    {
        var tenant = await BodyAsync(await CreateAsync("harbor-list"));

        var list = await _admin.GetFromJsonAsync<JsonElement>(Tenants, TestContext.Current.CancellationToken);

        var row = list.GetProperty("tenants").EnumerateArray().Single(row => row.GetProperty("id").GetGuid() == tenant.GetProperty("id").GetGuid());
        row.GetProperty("etag").GetString().ShouldBe(tenant.GetProperty("etag").GetString());
        row.GetProperty("market").GetString().ShouldBe("us");
    }

    [Fact]
    public async Task Tenants_are_for_platform_staff_only()
    {
        using var anonymous = PlatformRows.Browser(_api);

        using var list = await anonymous.GetAsync(Tenants, TestContext.Current.CancellationToken);
        using var created = await anonymous.PostAsJsonAsync(Tenants, Create("harbor-anon"), TestContext.Current.CancellationToken);

        list.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        created.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private static object Create(string slug) =>
        new { slug, name = $"Tenant {slug}", market = "US", currency = "USD", timeZone = "America/New_York" };

    private Task<HttpResponseMessage> CreateAsync(string slug) =>
        _admin.PostAsJsonAsync(Tenants, Create(slug), TestContext.Current.CancellationToken);

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string ifMatch, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        return await _admin.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private Task<HttpResponseMessage> DeleteAsync(JsonElement tenant) =>
        SendAsync(HttpMethod.Delete, $"{Tenants}/{tenant.GetProperty("id").GetGuid()}", tenant.GetProperty("etag").GetString()!);

    private async Task<JsonElement> GetAsync(Guid id) =>
        await _admin.GetFromJsonAsync<JsonElement>($"{Tenants}/{id}", TestContext.Current.CancellationToken);

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);

    private async Task<HttpStatusCode> StatusOnHostAsync(string host)
    {
        using var browser = SignInRows.Browser(_api, host);
        using var response = await browser.GetAsync("/api/auth/probe", TestContext.Current.CancellationToken);
        return response.StatusCode;
    }

    private async Task<List<AuditLogEntry>> EntriesAsync(Guid? tenantId = null)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        var key = tenantId?.ToString("D");
        return await scope.ServiceProvider.GetRequiredService<DemoDbContext>().AuditLog.AsNoTracking()
            .Where(entry => entry.TenantId == null && (entry.EntityType == "Tenant" || entry.EntityType == "UserSession"))
            .Where(entry => key == null || entry.EntityKey == key)
            .OrderBy(entry => entry.Seq)
            .ToListAsync(TestContext.Current.CancellationToken);
    }
}
