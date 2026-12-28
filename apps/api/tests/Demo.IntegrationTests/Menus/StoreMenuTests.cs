using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Data;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.PlatformAuth;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Access;
using Demo.Platform.Audit;
using Demo.Platform.Errors;
using Demo.Platform.Menus;
using Demo.Platform.Taxes;
using Demo.Platform.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Menus;

/// <summary>What a store changes about the shared menu (D9.3, D6.4): its own prices, what it hides, and what is sold out.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class StoreMenuTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string NeverSaved = "\"AAAAAAAAAAA=\"";

    private readonly string _host = $"s-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private Guid _tenant;
    private Guid _chicago;
    private Guid _austin;
    private Guid _burger;
    private Guid _rings;
    private HttpClient _owner = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "store-menu");
        await TenantRows.AddHostAsync(sql, _tenant, _host);
        await TenantRows.AddStoreAsync(sql, _tenant, "chicago");
        await TenantRows.AddStoreAsync(sql, _tenant, "austin");
        await TenantRows.ProvisionMenuAsync(sql, _tenant);
        (_chicago, _austin, _burger, _rings) = await InTenantAsync(async db =>
        {
            var food = await db.TaxCategories.Where(category => category.Kind == TaxCategoryKind.PreparedFood).Select(category => category.Id).SingleAsync(Ct);
            var burger = db.MenuItems.Add(new MenuItem { Name = "Burger", BasePrice = 14.50m, TaxCategoryId = food }).Entity;
            var side = db.ModifierGroups.Add(new ModifierGroup { Name = "Choose a side" }).Entity;
            var rings = db.ModifierOptions.Add(new ModifierOption { ModifierGroupId = side.Id, Name = "Onion rings", PriceDelta = 2m }).Entity;
            await db.SaveChangesAsync(Ct);
            var stores = await db.Stores.ToDictionaryAsync(store => store.Slug, store => store.Id, Ct);
            return (stores["chicago"], stores["austin"], burger.Id, rings.Id);
        });
        var email = SignInRows.NewEmail("owner");
        await SignInRows.AddOwnerAsync(sql, _tenant, await SignInRows.AddAccountAsync(sql, email, _password));
        _owner = await SignedInAsync(email);
    }

    public ValueTask DisposeAsync()
    {
        _owner.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task A_store_that_changed_nothing_sells_the_shared_menu()
    {
        var menu = await MenuAsync(_chicago);

        menu.GetProperty("storeId").GetGuid().ShouldBe(_chicago);
        menu.GetProperty("storeName").GetString().ShouldBe("Store chicago");
        menu.GetProperty("currency").GetString().ShouldBe("USD");
        menu.GetProperty("canChange").GetBoolean().ShouldBeTrue();
        menu.GetProperty("readOnlyReason").ValueKind.ShouldBe(JsonValueKind.Null);
        var burger = Burger(menu);
        burger.GetProperty("name").GetString().ShouldBe("Burger");
        Amount(burger, "basePrice").ShouldBe(1450);
        burger.GetProperty("price").ValueKind.ShouldBe(JsonValueKind.Null);
        burger.GetProperty("isHidden").GetBoolean().ShouldBeFalse();
        burger.GetProperty("sortOrder").ValueKind.ShouldBe(JsonValueKind.Null);
        burger.GetProperty("soldOut").ValueKind.ShouldBe(JsonValueKind.Null);
        Etag(burger).ShouldBe(NeverSaved);
        var rings = Rings(menu);
        rings.GetProperty("name").GetString().ShouldBe("Onion rings");
        rings.GetProperty("modifierGroupName").GetString().ShouldBe("Choose a side");
        Amount(rings, "basePriceDelta").ShouldBe(200);
        rings.GetProperty("priceDelta").ValueKind.ShouldBe(JsonValueKind.Null);
        Etag(rings).ShouldBe(NeverSaved);
    }

    [Fact]
    public async Task A_store_sets_and_clears_its_own_price_hiding_and_place_for_an_item()
    {
        using var saved = await PutAsync(Item(_chicago), NeverSaved, new { price = Usd(1595), isHidden = true, sortOrder = 3 });
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
        var etag = saved.Headers.ETag!.ToString();
        var chicago = Burger(await MenuAsync(_chicago));
        var austin = Burger(await MenuAsync(_austin));
        using var cleared = await PutAsync(Item(_chicago), etag, new { price = (object?)null, isHidden = false, sortOrder = (int?)null });

        Etag(await BodyAsync(saved)).ShouldBe(etag);
        Amount(chicago, "price").ShouldBe(1595);
        Amount(chicago, "basePrice").ShouldBe(1450);
        chicago.GetProperty("isHidden").GetBoolean().ShouldBeTrue();
        chicago.GetProperty("sortOrder").GetInt32().ShouldBe(3);
        Etag(chicago).ShouldBe(etag);
        austin.GetProperty("price").ValueKind.ShouldBe(JsonValueKind.Null);
        austin.GetProperty("isHidden").GetBoolean().ShouldBeFalse();
        cleared.StatusCode.ShouldBe(HttpStatusCode.OK);
        Burger(await MenuAsync(_chicago)).GetProperty("price").ValueKind.ShouldBe(JsonValueKind.Null);
        (await ActionsAsync()).ShouldBe(["storeMenuItem.created", "storeMenuItem.updated"], ignoreOrder: true);
    }

    [Fact]
    public async Task An_option_names_the_item_it_stands_for()
    {
        Rings(await MenuAsync(_chicago)).GetProperty("linkedMenuItemId").ValueKind.ShouldBe(JsonValueKind.Null);

        await InTenantAsync(db => db.ModifierOptions.Where(option => option.Id == _rings).ExecuteUpdateAsync(set => set.SetProperty(option => option.LinkedMenuItemId, _burger), Ct));

        Rings(await MenuAsync(_chicago)).GetProperty("linkedMenuItemId").GetGuid().ShouldBe(_burger);
    }

    [Fact]
    public async Task An_item_says_which_choices_have_too_few_options_left()
    {
        (await MenuAsync(_chicago)).GetProperty("lacking").GetArrayLength().ShouldBe(0);
        await InTenantAsync(async db =>
        {
            var mains = db.Categories.Add(new Category { MenuId = await db.Menus.Select(row => row.Id).SingleAsync(Ct), Name = "Mains" }).Entity;
            db.CategoryItems.Add(new CategoryItem { CategoryId = mains.Id, MenuItemId = _burger });
            var side = await db.ModifierOptions.Where(option => option.Id == _rings).Select(option => option.ModifierGroupId).SingleAsync(Ct);
            db.MenuItemModifierGroups.Add(new MenuItemModifierGroup { MenuItemId = _burger, ModifierGroupId = side, MinSelections = 1 });
            return await db.SaveChangesAsync(Ct);
        });
        using var soldOut = await PutAsync($"{Option(_chicago)}/sold-out", null, new { });

        soldOut.StatusCode.ShouldBe(HttpStatusCode.OK);
        var lacking = (await MenuAsync(_chicago)).GetProperty("lacking").EnumerateArray().ShouldHaveSingleItem();
        lacking.GetProperty("menuItemId").GetGuid().ShouldBe(_burger);
        lacking.GetProperty("modifierGroupNames").EnumerateArray().Select(name => name.GetString()).ShouldBe(["Choose a side"]);
        (await MenuAsync(_austin)).GetProperty("lacking").GetArrayLength().ShouldBe(0);

        var meal = await InTenantAsync(async db =>
        {
            // The burger is sold only in the meal from now on.
            var taxes = await db.MenuItems.Where(item => item.Id == _burger).Select(item => item.TaxCategoryId).SingleAsync(Ct);
            var meal = db.MenuItems.Add(new MenuItem { Kind = MenuItemKind.Combo, Name = "Burger meal", BasePrice = 18m, TaxCategoryId = taxes }).Entity;
            var main = db.ModifierGroups.Add(new ModifierGroup { Name = "Main" }).Entity;
            db.ModifierOptions.Add(new ModifierOption { ModifierGroupId = main.Id, Name = "Burger", LinkedMenuItemId = _burger });
            db.MenuItemModifierGroups.Add(new MenuItemModifierGroup { MenuItemId = meal.Id, ModifierGroupId = main.Id, MinSelections = 1 });
            await db.SaveChangesAsync(Ct);
            await db.CategoryItems.Where(link => link.MenuItemId == _burger).ExecuteUpdateAsync(set => set.SetProperty(link => link.MenuItemId, meal.Id), Ct);
            return meal.Id;
        });

        (await MenuAsync(_chicago)).GetProperty("lacking").EnumerateArray().Select(row => row.GetProperty("menuItemId").GetGuid()).ShouldBe([meal, _burger], ignoreOrder: true);
    }

    [Fact]
    public async Task A_store_sets_its_own_price_and_hiding_for_an_option()
    {
        using var saved = await PutAsync(Option(_chicago), NeverSaved, new { priceDelta = Usd(0), isHidden = true });

        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
        var rings = Rings(await MenuAsync(_chicago));
        Amount(rings, "priceDelta").ShouldBe(0);
        Amount(rings, "basePriceDelta").ShouldBe(200);
        rings.GetProperty("isHidden").GetBoolean().ShouldBeTrue();
        Etag(rings).ShouldBe(saved.Headers.ETag!.ToString());
        Rings(await MenuAsync(_austin)).GetProperty("isHidden").GetBoolean().ShouldBeFalse();
        (await ActionsAsync()).ShouldBe(["storeModifierOption.created"]);
    }

    [Fact]
    public async Task A_change_needs_the_version_it_was_made_from()
    {
        var change = new { price = Usd(1595), isHidden = false };
        using var missing = await PutAsync(Item(_chicago), null, change);
        using var first = await PutAsync(Item(_chicago), NeverSaved, change);
        using var stale = await PutAsync(Item(_chicago), NeverSaved, change);
        using var missingOption = await PutAsync(Option(_chicago), null, new { isHidden = true });
        using var firstOption = await PutAsync(Option(_chicago), NeverSaved, new { isHidden = true });
        using var staleOption = await PutAsync(Option(_chicago), NeverSaved, new { isHidden = true });

        await ShouldBeProblemAsync(missing, HttpStatusCode.PreconditionRequired, ErrorCatalogue.PreconditionRequired);
        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldBeProblemAsync(stale, HttpStatusCode.PreconditionFailed, ErrorCatalogue.PreconditionFailed);
        await ShouldBeProblemAsync(missingOption, HttpStatusCode.PreconditionRequired, ErrorCatalogue.PreconditionRequired);
        firstOption.StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldBeProblemAsync(staleOption, HttpStatusCode.PreconditionFailed, ErrorCatalogue.PreconditionFailed);
    }

    [Fact]
    public async Task Bad_values_are_refused_field_by_field()
    {
        using var item = await PutAsync(Item(_chicago), NeverSaved, new { price = new { amount = 100, currency = "AUD" }, sortOrder = -1 });
        using var option = await PutAsync(Option(_chicago), NeverSaved, new { priceDelta = Usd(-1) });
        using var noTime = await PutAsync($"{Item(_chicago)}/sold-out", null, new { forHours = 0 });
        using var tooLong = await PutAsync($"{Item(_chicago)}/sold-out", null, new { forHours = 169 });

        (await ErrorFieldsAsync(item)).ShouldBe(["price", "isHidden", "sortOrder"], ignoreOrder: true);
        (await ErrorFieldsAsync(option)).ShouldBe(["priceDelta", "isHidden"], ignoreOrder: true);
        (await ErrorFieldsAsync(noTime)).ShouldBe(["forHours"]);
        (await ErrorFieldsAsync(tooLong)).ShouldBe(["forHours"]);
        (await ActionsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Sold_out_is_kept_apart_from_price_edits_with_its_end_time_and_who_set_it()
    {
        using var price = await PutAsync(Item(_chicago), NeverSaved, new { price = Usd(1595), isHidden = false });
        using var item = await PutAsync($"{Item(_chicago)}/sold-out", null, new { forHours = 24 });
        using var option = await PutAsync($"{Option(_chicago)}/sold-out", null, new { });
        item.StatusCode.ShouldBe(HttpStatusCode.OK, await item.Content.ReadAsStringAsync(Ct));
        option.StatusCode.ShouldBe(HttpStatusCode.OK);
        var menu = await MenuAsync(_chicago);
        using var noEnd = await PutAsync($"{Item(_chicago)}/sold-out", null, new { });
        var again = Burger(await MenuAsync(_chicago)).GetProperty("soldOut");
        using var back = await _owner.DeleteAsync($"{Item(_chicago)}/sold-out", Ct);
        using var backTwice = await _owner.DeleteAsync($"{Item(_chicago)}/sold-out", Ct);
        var after = await MenuAsync(_chicago);

        var soldOut = Burger(menu).GetProperty("soldOut");
        soldOut.GetProperty("until").GetDateTimeOffset().ShouldBe(DateTimeOffset.UtcNow.AddHours(24), TimeSpan.FromMinutes(5));
        soldOut.GetProperty("setBy").GetString().ShouldBe(await OwnerNameAsync());
        Etag(Burger(menu)).ShouldBe(price.Headers.ETag!.ToString());
        Rings(menu).GetProperty("soldOut").GetProperty("until").ValueKind.ShouldBe(JsonValueKind.Null);
        Burger(await MenuAsync(_austin)).GetProperty("soldOut").ValueKind.ShouldBe(JsonValueKind.Null);
        again.GetProperty("until").ValueKind.ShouldBe(JsonValueKind.Null);
        back.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        backTwice.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        Burger(after).GetProperty("soldOut").ValueKind.ShouldBe(JsonValueKind.Null);
        Rings(after).GetProperty("soldOut").ValueKind.ShouldBe(JsonValueKind.Object);
        (await ActionsAsync()).ShouldBe(["storeMenuItem.created", "storeSoldOut.created", "storeSoldOut.updated", "storeSoldOut.deleted"], ignoreOrder: true);
    }

    [Fact]
    public async Task Something_sold_out_until_a_time_is_back_once_it_passes()
    {
        using var set = await PutAsync($"{Item(_chicago)}/sold-out", null, new { forHours = 1 });
        await using (var connection = await sql.OpenAsync(DbLogin.Jobs))
        {
            await using var command = new SqlCommand("UPDATE app.StoreSoldOut SET UntilUtc = DATEADD(minute, -1, SYSUTCDATETIME())", connection);
            (await command.ExecuteNonQueryAsync(Ct)).ShouldBe(1);
        }

        var passed = Burger(await MenuAsync(_chicago)).GetProperty("soldOut");
        using var setAgain = await PutAsync($"{Item(_chicago)}/sold-out", null, new { });

        passed.ValueKind.ShouldBe(JsonValueKind.Null);
        setAgain.StatusCode.ShouldBe(HttpStatusCode.OK);
        Burger(await MenuAsync(_chicago)).GetProperty("soldOut").ValueKind.ShouldBe(JsonValueKind.Object);
    }

    [Fact]
    public async Task A_one_store_manager_changes_only_their_own_store()
    {
        var (manager, own, other) = await OneStoreMemberAsync(Permissions.Menus.Read, Permissions.Menus.Write);
        using var browser = manager;

        var menu = await MenuAsync(own, browser);
        using var price = await PutAsync(Item(own), NeverSaved, new { price = Usd(1595), isHidden = false }, browser);
        using var soldOut = await PutAsync($"{Option(own)}/sold-out", null, new { }, browser);
        using var otherMenu = await browser.GetAsync(Path(other), Ct);
        using var otherPrice = await PutAsync(Item(other), NeverSaved, new { price = Usd(1595), isHidden = false }, browser);
        using var otherOption = await PutAsync(Option(other), NeverSaved, new { isHidden = true }, browser);
        using var otherSoldOut = await PutAsync($"{Item(other)}/sold-out", null, new { }, browser);
        using var otherBack = await browser.DeleteAsync($"{Option(other)}/sold-out", Ct);

        menu.GetProperty("canChange").GetBoolean().ShouldBeTrue();
        price.StatusCode.ShouldBe(HttpStatusCode.OK);
        soldOut.StatusCode.ShouldBe(HttpStatusCode.OK);
        foreach (var refused in new[] { otherMenu, otherPrice, otherOption, otherSoldOut, otherBack })
        {
            await ShouldBeProblemAsync(refused, HttpStatusCode.NotFound, ErrorCatalogue.NotFound);
        }
    }

    [Fact]
    public async Task Someone_who_can_only_read_menus_sees_why_they_cannot_change_a_store()
    {
        var (reader, own, _) = await OneStoreMemberAsync(Permissions.Menus.Read);
        using var browser = reader;

        var menu = await MenuAsync(own, browser);
        using var refused = await PutAsync(Item(own), NeverSaved, new { isHidden = true }, browser);

        menu.GetProperty("canChange").GetBoolean().ShouldBeFalse();
        menu.GetProperty("readOnlyReason").GetString().ShouldBe("Your role can't change the menu.");
        await ShouldBeProblemAsync(refused, HttpStatusCode.Forbidden, ErrorCatalogue.PermissionDenied);
    }

    [Fact]
    public async Task A_shared_demo_restaurants_stores_can_change_prices_and_sold_out()
    {
        await TenantRows.MarkSeededAsync(sql, _tenant);

        using var price = await PutAsync(Item(_chicago), NeverSaved, new { price = Usd(1595), isHidden = true });
        using var soldOut = await PutAsync($"{Item(_chicago)}/sold-out", null, new { });

        price.StatusCode.ShouldBe(HttpStatusCode.OK);
        soldOut.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_support_session_marks_something_sold_out_in_nobodys_name_once_changes_are_allowed()
    {
        var email = SignInRows.NewEmail("staff");
        var (key, _) = await PlatformRows.AddMfaAsync(sql, await PlatformRows.AddStaffAsync(sql, email, _password));
        using var admin = PlatformRows.Browser(sql.Api);
        await PlatformRows.SignedInAsync(admin, email, _password, SignInRows.CodeFor(key, DateTimeOffset.UtcNow));
        using var started = await admin.PostAsJsonAsync("/api/platform/support-sessions", new { tenantId = _tenant, reason = "Ticket 2001" }, Ct);
        var session = (await BodyAsync(started)).GetProperty("id").GetGuid();
        using var handoff = await admin.PostAsync($"/api/platform/support-sessions/{session}/handoff", null, Ct);
        var code = new Uri((await BodyAsync(handoff)).GetProperty("url").GetString()!).Fragment["#code=".Length..];
        using var support = SignInRows.Browser(sql.Api, _host);
        (await support.PostAsJsonAsync("/api/auth/support", new { code }, Ct)).Dispose();

        var looking = await MenuAsync(_chicago, support);
        using var allowed = await admin.PostAsJsonAsync($"/api/platform/support-sessions/{session}/allow-changes", new { reason = "The owner asked" }, Ct);
        using var marked = await PutAsync($"{Item(_chicago)}/sold-out", null, new { }, support);

        looking.GetProperty("canChange").GetBoolean().ShouldBeFalse();
        looking.GetProperty("readOnlyReason").GetString().ShouldBe("This support session can only look.");
        allowed.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        marked.StatusCode.ShouldBe(HttpStatusCode.OK, await marked.Content.ReadAsStringAsync(Ct));
        (await BodyAsync(marked)).GetProperty("setBy").ValueKind.ShouldBe(JsonValueKind.Null);
        Burger(await MenuAsync(_chicago)).GetProperty("soldOut").ValueKind.ShouldBe(JsonValueKind.Object);
    }

    [Fact]
    public async Task Something_archived_from_the_shared_menu_is_gone_from_every_store()
    {
        await InTenantAsync(async db =>
        {
            (await db.MenuItems.AsTracking().SingleAsync(Ct)).ArchivedAtUtc = DateTime.UtcNow;
            (await db.ModifierOptions.AsTracking().SingleAsync(Ct)).ArchivedAtUtc = DateTime.UtcNow;
            return await db.SaveChangesAsync(Ct);
        });

        var menu = await MenuAsync(_chicago);
        using var item = await PutAsync(Item(_chicago), NeverSaved, new { isHidden = true });
        using var option = await PutAsync($"{Option(_chicago)}/sold-out", null, new { });

        menu.GetProperty("items").GetArrayLength().ShouldBe(0);
        menu.GetProperty("options").GetArrayLength().ShouldBe(0);
        await ShouldBeProblemAsync(item, HttpStatusCode.NotFound, ErrorCatalogue.NotFound);
        await ShouldBeProblemAsync(option, HttpStatusCode.NotFound, ErrorCatalogue.NotFound);
    }

    private static string Path(Guid store) => $"/api/backoffice/stores/{store}/menu";

    private static object Usd(long amount) => new { amount, currency = "USD" };

    private static long Amount(JsonElement row, string price) => row.GetProperty(price).GetProperty("amount").GetInt64();

    private static string Etag(JsonElement row) => row.GetProperty("etag").GetString()!;

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response) => await response.Content.ReadFromJsonAsync<JsonElement>(Ct);

    private static async Task<List<string>> ErrorFieldsAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        return [.. (await BodyAsync(response)).GetProperty("errors").EnumerateObject().Select(field => JsonNamingPolicy.CamelCase.ConvertName(field.Name))];
    }

    private static Task ShouldBeProblemAsync(HttpResponseMessage response, HttpStatusCode status, ErrorDefinition error) =>
        ProblemResponse.ShouldBeAsync(response, status, error.Code);

    private string Item(Guid store) => $"{Path(store)}/items/{_burger}";

    private string Option(Guid store) => $"{Path(store)}/options/{_rings}";

    private JsonElement Burger(JsonElement menu) => menu.GetProperty("items").EnumerateArray().Single(item => item.GetProperty("menuItemId").GetGuid() == _burger);

    private JsonElement Rings(JsonElement menu) =>
        menu.GetProperty("options").EnumerateArray().Single(option => option.GetProperty("modifierOptionId").GetGuid() == _rings);

    private async Task<JsonElement> MenuAsync(Guid store, HttpClient? browser = null)
    {
        using var response = await (browser ?? _owner).GetAsync(Path(store), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await BodyAsync(response);
    }

    private async Task<HttpResponseMessage> PutAsync(string path, string? etag, object body, HttpClient? browser = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(body) };
        if (etag is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", etag);
        }

        return await (browser ?? _owner).SendAsync(request, Ct);
    }

    /// <summary>What the tenant's audit log says staff did to its stores' menus, each action once.</summary>
    private Task<List<string>> ActionsAsync() => InTenantAsync(db => db.AuditLog
        .Where(entry => entry.ActorType == ActorType.StaffMember && entry.Action.StartsWith("store"))
        .Select(entry => entry.Action)
        .Distinct()
        .ToListAsync(Ct));

    private Task<string> OwnerNameAsync() => InTenantAsync(db => db.Memberships.Select(member => member.DisplayName).SingleAsync(Ct));

    /// <summary>A member who works in one store, with that store and one they don't work in.</summary>
    private async Task<(HttpClient Browser, Guid Own, Guid Other)> OneStoreMemberAsync(params string[] permissions)
    {
        var email = SignInRows.NewEmail("member");
        var membership = await SignInRows.AddMemberWithRoleAsync(sql, _tenant, await SignInRows.AddAccountAsync(sql, email, _password), null, permissions);
        await InviteRows.LimitToFirstStoreAsync(sql, _tenant, membership);
        var own = await InTenantAsync(db => db.MembershipStores.Where(row => row.MembershipId == membership).Select(row => row.StoreId).SingleAsync(Ct));
        return (await SignedInAsync(email), own, own == _chicago ? _austin : _chicago);
    }

    private async Task<HttpClient> SignedInAsync(string email)
    {
        var browser = SignInRows.Browser(sql.Api, _host);
        await SignInRows.SignedInAsync(browser, email, _password);
        return browser;
    }

    private async Task<T> InTenantAsync<T>(Func<DemoDbContext, Task<T>> work)
    {
        await using var services = sql.CreateServices(TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);
        return await work(scope.ServiceProvider.GetRequiredService<DemoDbContext>());
    }
}
