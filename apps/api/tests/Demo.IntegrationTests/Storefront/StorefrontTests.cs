using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Data;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Menus;
using Demo.Platform.Ordering;
using Demo.Platform.Taxes;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Storefront;

/// <summary>What anyone sees of a restaurant without signing in (D9.3): its stores and what each sells.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class StorefrontTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly string _host = $"f-{Guid.NewGuid():N}.demo.localhost";
    private Guid _tenant;
    private HttpClient _visitor = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "storefront");
        await TenantRows.AddHostAsync(sql, _tenant, _host);
        await TenantRows.AddStoreAsync(sql, _tenant, "chicago");
        await TenantRows.AddStoreAsync(sql, _tenant, "austin");
        await TenantRows.ProvisionMenuAsync(sql, _tenant);
        _visitor = SignInRows.Browser(sql.Api, _host);
    }

    public ValueTask DisposeAsync()
    {
        _visitor.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task The_list_has_the_stores_that_take_orders_and_when_they_open()
    {
        await TenantRows.AddStoreAsync(sql, _tenant, "boston");
        await TenantRows.AddStoreAsync(sql, _tenant, "closed-down");
        await InTenantAsync(async db =>
        {
            var stores = await db.Stores.AsTracking().ToDictionaryAsync(store => store.Slug, Ct);
            stores["boston"].Status = StoreStatus.Inactive;
            stores["closed-down"].ArchivedAtUtc = DateTime.UtcNow;
            db.StoreOpeningPeriods.AddRange(Enum.GetValues<DayOfWeek>().Select(day =>
                new StoreOpeningPeriod { StoreId = stores["austin"].Id, Day = day, OpensAt = new(0, 0), ClosesAt = new(0, 0) }));
            return await db.SaveChangesAsync(Ct);
        });

        var list = await _visitor.GetFromJsonAsync<JsonElement>("/api/storefront/stores", Ct);

        list.GetProperty("restaurantName").GetString().ShouldNotBeNullOrEmpty();
        list.GetProperty("stores").EnumerateArray().Select(store => (store.GetProperty("slug").GetString(), store.GetProperty("isOpen").GetBoolean()))
            .ShouldBe([("austin", true), ("chicago", false)]);
        list.GetProperty("stores")[1].GetProperty("opensAt").ValueKind.ShouldBe(JsonValueKind.Null);
        foreach (var slug in new[] { "boston", "closed-down", "nowhere" })
        {
            using var response = await _visitor.GetAsync(Menu(slug), Ct);
            await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.NotFound, "request.not_found");
        }
    }

    [Fact]
    public async Task The_menu_says_which_orders_the_store_takes_online()
    {
        await InTenantAsync(async db =>
        {
            var austin = await db.Stores.Where(store => store.Slug == "austin").Select(store => store.Id).SingleAsync(Ct);
            db.StoreOrderingSettings.Add(new StoreOrderingSettings { StoreId = austin, WebPickup = false, WebScheduledPickup = false, WebDelivery = true, WebTable = true });
            return await db.SaveChangesAsync(Ct);
        });

        (await OrderTypesAsync("chicago")).ShouldBe(["pickup"]);
        (await OrderTypesAsync("austin")).ShouldBe(["delivery", "dineIn"], ignoreOrder: true);

        await TenantRows.DisableFeatureAsync(sql, _tenant, TenantFeatures.Delivery);
        (await OrderTypesAsync("austin")).ShouldBe(["dineIn"], "the plan has no delivery");

        async Task<List<string?>> OrderTypesAsync(string slug) =>
            [.. (await _visitor.GetFromJsonAsync<JsonElement>(Menu(slug), Ct)).GetProperty("orderTypes").EnumerateArray().Select(type => type.GetString())];
    }

    [Fact]
    public async Task Hidden_and_archived_rows_never_leave_the_api()
    {
        await InTenantAsync(async db =>
        {
            var food = await db.TaxCategories.Where(category => category.Kind == TaxCategoryKind.PreparedFood).Select(category => category.Id).SingleAsync(Ct);
            var menu = await db.Menus.Select(row => row.Id).SingleAsync(Ct);
            var chicago = await db.Stores.Where(store => store.Slug == "chicago").Select(store => store.Id).SingleAsync(Ct);
            var shown = db.Categories.Add(new Category { MenuId = menu, Name = "Mains" }).Entity;
            var gone = db.Categories.Add(new Category { MenuId = menu, Name = "Secret category", ArchivedAtUtc = DateTime.UtcNow }).Entity;
            var burger = Item("Burger", shown);
            Item("Secret archived", shown).ArchivedAtUtc = DateTime.UtcNow;
            Item("Secret in archived category", gone);
            db.StoreMenuItems.Add(new StoreMenuItem { StoreId = chicago, MenuItemId = Item("Hidden item", shown).Id, IsHidden = true });
            db.StoreMenuItems.Add(new StoreMenuItem { StoreId = chicago, MenuItemId = burger.Id, Price = 15.95m });
            var side = db.ModifierGroups.Add(new ModifierGroup { Name = "Choose a side", KitchenName = "Secret kitchen name", MinSelections = 1 }).Entity;
            db.MenuItemModifierGroups.Add(new MenuItemModifierGroup { MenuItemId = burger.Id, ModifierGroupId = side.Id });
            db.ModifierOptions.Add(new ModifierOption { ModifierGroupId = side.Id, Name = "Fries", IsDefault = true });
            db.ModifierOptions.Add(new ModifierOption { ModifierGroupId = side.Id, Name = "Secret option", SortOrder = 1, ArchivedAtUtc = DateTime.UtcNow });
            var rings = db.ModifierOptions.Add(new ModifierOption { ModifierGroupId = side.Id, Name = "Hidden rings", SortOrder = 2 }).Entity;
            db.StoreModifierOptions.Add(new StoreModifierOption { StoreId = chicago, ModifierOptionId = rings.Id, IsHidden = true });
            return await db.SaveChangesAsync(Ct);

            MenuItem Item(string name, Category category)
            {
                var item = db.MenuItems.Add(new MenuItem { Name = name, BasePrice = 14.50m, TaxCategoryId = food }).Entity;
                db.CategoryItems.Add(new CategoryItem { CategoryId = category.Id, MenuItemId = item.Id });
                return item;
            }
        });

        var chicago = await _visitor.GetStringAsync(Menu("chicago"), Ct);
        var austin = await _visitor.GetStringAsync(Menu("austin"), Ct);

        chicago.ShouldNotContain("Secret");
        chicago.ShouldNotContain("Hidden");
        austin.ShouldNotContain("Secret");
        austin.ShouldContain("Hidden item");
        var menu = JsonSerializer.Deserialize<JsonElement>(chicago);
        menu.GetProperty("currency").GetString().ShouldBe("USD");
        menu.GetProperty("pricesIncludeTax").GetBoolean().ShouldBeFalse();
        var burger = menu.GetProperty("items").EnumerateArray().ShouldHaveSingleItem();
        menu.GetProperty("categories")[0].GetProperty("itemIds")[0].GetGuid().ShouldBe(burger.GetProperty("id").GetGuid());
        burger.GetProperty("price").GetProperty("amount").GetInt64().ShouldBe(1595);
        burger.GetProperty("isSoldOut").GetBoolean().ShouldBeFalse();
        burger.GetProperty("modifierGroups")[0].GetProperty("options").EnumerateArray().ShouldHaveSingleItem()
            .GetProperty("isDefault").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task A_stores_own_price_for_a_choice_counts_there_and_nowhere_else()
    {
        var (burger, rings) = await InTenantAsync(async db =>
        {
            var item = db.MenuItems.Add(new MenuItem
            {
                Name = "Burger",
                BasePrice = 10m,
                TaxCategoryId = await db.TaxCategories.Where(category => category.Kind == TaxCategoryKind.PreparedFood).Select(category => category.Id).SingleAsync(Ct),
            }).Entity;
            var mains = db.Categories.Add(new Category { MenuId = await db.Menus.Select(row => row.Id).SingleAsync(Ct), Name = "Mains" }).Entity;
            db.CategoryItems.Add(new CategoryItem { CategoryId = mains.Id, MenuItemId = item.Id });
            var side = db.ModifierGroups.Add(new ModifierGroup { Name = "Choose a side" }).Entity;
            db.MenuItemModifierGroups.Add(new MenuItemModifierGroup { MenuItemId = item.Id, ModifierGroupId = side.Id });
            var option = db.ModifierOptions.Add(new ModifierOption { ModifierGroupId = side.Id, Name = "Onion rings", PriceDelta = 2m }).Entity;
            var chicago = await db.Stores.Where(store => store.Slug == "chicago").Select(store => store.Id).SingleAsync(Ct);
            db.StoreModifierOptions.Add(new StoreModifierOption { StoreId = chicago, ModifierOptionId = option.Id, PriceDelta = 2.5m });
            await db.SaveChangesAsync(Ct);
            return (item.Id, option.Id);
        });

        (await PricesAsync("chicago")).ShouldBe((250, 1250));
        (await PricesAsync("austin")).ShouldBe((200, 1200));

        async Task<(long Shown, long Charged)> PricesAsync(string slug)
        {
            var menu = await _visitor.GetFromJsonAsync<JsonElement>(Menu(slug), Ct);
            using var quoted = await _visitor.PostAsJsonAsync(
                $"/api/storefront/{slug}/quote", new { orderType = "pickup", lines = new[] { new { menuItemId = burger, quantity = 1, optionIds = new[] { rings } } } }, Ct);
            quoted.StatusCode.ShouldBe(HttpStatusCode.OK, await quoted.Content.ReadAsStringAsync(Ct));
            return (
                menu.GetProperty("items")[0].GetProperty("modifierGroups")[0].GetProperty("options")[0].GetProperty("priceDelta").GetProperty("amount").GetInt64(),
                (await quoted.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("subtotal").GetProperty("amount").GetInt64());
        }
    }

    [Fact]
    public async Task A_combo_names_its_parts_and_the_menu_has_each_with_its_own_choices_once()
    {
        var (burger, cola) = await InTenantAsync(async db =>
        {
            var food = await db.TaxCategories.Where(category => category.Kind == TaxCategoryKind.PreparedFood).Select(category => category.Id).SingleAsync(Ct);
            var mains = db.Categories.Add(new Category { MenuId = await db.Menus.Select(row => row.Id).SingleAsync(Ct), Name = "Mains" }).Entity;
            var meal = Item("Burger meal", MenuItemKind.Combo);
            db.CategoryItems.Add(new CategoryItem { CategoryId = mains.Id, MenuItemId = meal.Id });
            var (burger, cola) = (Item("Burger"), Item("Cola"));
            Offer(burger, "Extras", new() { Name = "No pickles" });
            Offer(meal, "Main", new() { Name = "Burger", LinkedMenuItemId = burger.Id, IsDefault = true });
            Offer(meal, "Drink", new() { Name = "Cola", LinkedMenuItemId = cola.Id, IsDefault = true });
            Offer(meal, "Second main", new() { Name = "Another burger", LinkedMenuItemId = burger.Id });
            db.StoreSoldOuts.Add(new StoreSoldOut
            {
                StoreId = await db.Stores.Where(store => store.Slug == "chicago").Select(store => store.Id).SingleAsync(Ct),
                MenuItemId = cola.Id,
            });
            await db.SaveChangesAsync(Ct);
            return (burger.Id, cola.Id);

            MenuItem Item(string name, MenuItemKind kind = MenuItemKind.Standard) =>
                db.MenuItems.Add(new MenuItem { Kind = kind, Name = name, BasePrice = 10m, TaxCategoryId = food }).Entity;

            void Offer(MenuItem item, string name, ModifierOption option)
            {
                var group = db.ModifierGroups.Add(new ModifierGroup { Name = name }).Entity;
                db.MenuItemModifierGroups.Add(new MenuItemModifierGroup { MenuItemId = item.Id, ModifierGroupId = group.Id, SortOrder = name == "Drink" ? 1 : name == "Second main" ? 2 : 0 });
                db.ModifierOptions.Add(new ModifierOption
                {
                    ModifierGroupId = group.Id,
                    Name = option.Name,
                    LinkedMenuItemId = option.LinkedMenuItemId,
                    IsDefault = option.IsDefault,
                });
            }
        });

        var menu = await _visitor.GetFromJsonAsync<JsonElement>(Menu("chicago"), Ct);

        var meal = menu.GetProperty("items").EnumerateArray().ShouldHaveSingleItem();
        meal.GetProperty("kind").GetString().ShouldBe("combo");
        var options = meal.GetProperty("modifierGroups").EnumerateArray().Select(group => group.GetProperty("options")[0]).ToList();
        options.Select(option => (option.GetProperty("partId").GetGuid(), option.GetProperty("isSoldOut").GetBoolean(), option.GetProperty("isDefault").GetBoolean()))
            .ShouldBe([(burger, false, true), (cola, true, false), (burger, false, false)]);
        var parts = menu.GetProperty("parts").EnumerateArray().ToList();
        parts.Select(part => part.GetProperty("menuItemId").GetGuid()).ShouldBe([burger, cola]);
        var pickles = parts[0].GetProperty("modifierGroups")[0].GetProperty("options")[0];
        pickles.GetProperty("name").GetString().ShouldBe("No pickles");
        pickles.GetProperty("partId").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task An_item_says_which_meal_to_offer_while_the_store_has_it()
    {
        var (burger, meal) = await InTenantAsync(async db =>
        {
            var food = await db.TaxCategories.Where(category => category.Kind == TaxCategoryKind.PreparedFood).Select(category => category.Id).SingleAsync(Ct);
            var mains = db.Categories.Add(new Category { MenuId = await db.Menus.Select(row => row.Id).SingleAsync(Ct), Name = "Mains" }).Entity;
            var meal = db.MenuItems.Add(new MenuItem { Kind = MenuItemKind.Combo, Name = "Burger meal", BasePrice = 12m, TaxCategoryId = food }).Entity;
            var burger = db.MenuItems.Add(new MenuItem { Name = "Burger", BasePrice = 10m, TaxCategoryId = food, MealUpgradeComboId = meal.Id }).Entity;
            db.CategoryItems.AddRange(new CategoryItem { CategoryId = mains.Id, MenuItemId = meal.Id }, new CategoryItem { CategoryId = mains.Id, MenuItemId = burger.Id });
            var group = db.ModifierGroups.Add(new ModifierGroup { Name = "Main", MinSelections = 1, MaxSelections = 1 }).Entity;
            db.MenuItemModifierGroups.Add(new MenuItemModifierGroup { MenuItemId = meal.Id, ModifierGroupId = group.Id });
            db.ModifierOptions.Add(new ModifierOption { ModifierGroupId = group.Id, Name = "Burger", LinkedMenuItemId = burger.Id });
            await db.SaveChangesAsync(Ct);
            return (burger.Id, meal.Id);
        });

        var offered = await MealOfAsync(burger);
        await InTenantAsync(async db =>
        {
            var store = await db.Stores.Where(row => row.Slug == "chicago").Select(row => row.Id).SingleAsync(Ct);
            db.StoreSoldOuts.Add(new StoreSoldOut { StoreId = store, MenuItemId = meal });
            return await db.SaveChangesAsync(Ct);
        });
        var soldOut = await MealOfAsync(burger);

        offered.GetGuid().ShouldBe(meal);
        soldOut.ValueKind.ShouldBe(JsonValueKind.Null);

        async Task<JsonElement> MealOfAsync(Guid itemId)
        {
            var menu = await _visitor.GetFromJsonAsync<JsonElement>(Menu("chicago"), Ct);
            return menu.GetProperty("items").EnumerateArray().Single(item => item.GetProperty("id").GetGuid() == itemId).GetProperty("mealComboId");
        }
    }

    [Fact]
    public async Task An_item_in_two_categories_comes_once_with_its_picture_and_no_sold_out_default()
    {
        await InTenantAsync(async db =>
        {
            var food = await db.TaxCategories.Where(category => category.Kind == TaxCategoryKind.PreparedFood).Select(category => category.Id).SingleAsync(Ct);
            var menu = await db.Menus.Select(row => row.Id).SingleAsync(Ct);
            var chicago = await db.Stores.Where(store => store.Slug == "chicago").Select(store => store.Id).SingleAsync(Ct);
            var photo = db.MenuImages.Add(new MenuImage { SmallWidth = 400, SmallHeight = 300, LargeWidth = 1600, LargeHeight = 1200, UnusedSinceUtc = null }).Entity;
            var burger = db.MenuItems.Add(new MenuItem { Name = "Burger", BasePrice = 14.50m, TaxCategoryId = food, ImageId = photo.Id }).Entity;
            var soup = db.MenuItems.Add(new MenuItem { Name = "Soup", BasePrice = 6m, TaxCategoryId = food, PresetImageKey = "soup" }).Entity;
            foreach (var (name, place) in new[] { ("Favorites", 0), ("Mains", 1) })
            {
                var category = db.Categories.Add(new Category { MenuId = menu, Name = name, SortOrder = place }).Entity;
                db.CategoryItems.Add(new CategoryItem { CategoryId = category.Id, MenuItemId = burger.Id });
                db.CategoryItems.Add(new CategoryItem { CategoryId = category.Id, MenuItemId = soup.Id, SortOrder = 1 });
            }

            var side = db.ModifierGroups.Add(new ModifierGroup { Name = "Choose a side" }).Entity;
            db.MenuItemModifierGroups.Add(new MenuItemModifierGroup { MenuItemId = burger.Id, ModifierGroupId = side.Id });
            var fries = db.ModifierOptions.Add(new ModifierOption { ModifierGroupId = side.Id, Name = "Fries", IsDefault = true }).Entity;
            db.StoreSoldOuts.Add(new StoreSoldOut { StoreId = chicago, ModifierOptionId = fries.Id });
            return await db.SaveChangesAsync(Ct);
        });

        var menu = await _visitor.GetFromJsonAsync<JsonElement>(Menu("chicago"), Ct);

        menu.GetProperty("categories").GetArrayLength().ShouldBe(2);
        var items = menu.GetProperty("items").EnumerateArray().ToList();
        items.Select(item => item.GetProperty("name").GetString()).ShouldBe(["Burger", "Soup"]);
        items[0].GetProperty("image").GetProperty("small").GetProperty("width").GetInt32().ShouldBe(400);
        items[1].GetProperty("image").GetProperty("small").GetProperty("url").GetString()!.ShouldEndWith("/soup.svg");
        var option = items[0].GetProperty("modifierGroups")[0].GetProperty("options")[0];
        option.GetProperty("isSoldOut").GetBoolean().ShouldBeTrue();
        option.GetProperty("isDefault").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task An_answer_that_ends_a_session_is_not_cached_for_others()
    {
        var email = SignInRows.NewEmail("gone");
        var password = SignInRows.NewPassword();
        var membership = await SignInRows.AddMemberWithRoleAsync(sql, _tenant, await SignInRows.AddAccountAsync(sql, email, password), null);
        await SignInRows.SignedInAsync(_visitor, email, password);
        await SignInRows.ArchiveMemberAsync(sql, _tenant, membership);

        using var response = await _visitor.GetAsync(Menu("chicago"), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.Contains("Set-Cookie").ShouldBeTrue();
        response.Headers.CacheControl!.Public.ShouldBeFalse();
    }

    [Fact]
    public async Task An_unchanged_menu_answers_304_and_a_changed_one_doesnt()
    {
        using var first = await _visitor.GetAsync(Menu("chicago"), Ct);
        using var unchanged = await GetAsync(first.Headers.ETag!.ToString());
        await InTenantAsync(async db =>
        {
            var store = await db.Stores.AsTracking().SingleAsync(row => row.Slug == "chicago", Ct);
            store.Name = "Chicago Loop";
            return await db.SaveChangesAsync(Ct);
        });
        using var changed = await GetAsync(first.Headers.ETag!.ToString());

        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        first.Headers.CacheControl!.ToString().ShouldBe("public, no-cache");
        unchanged.StatusCode.ShouldBe(HttpStatusCode.NotModified);
        changed.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await changed.Content.ReadAsStringAsync(Ct)).ShouldContain("Chicago Loop");

        async Task<HttpResponseMessage> GetAsync(string etag)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, Menu("chicago"));
            request.Headers.TryAddWithoutValidation("If-None-Match", etag);
            return await _visitor.SendAsync(request, Ct);
        }
    }

    private static string Menu(string slug) => $"/api/storefront/{slug}/menu";

    private async Task<T> InTenantAsync<T>(Func<DemoDbContext, Task<T>> work)
    {
        await using var services = sql.CreateServices(TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);
        return await work(scope.ServiceProvider.GetRequiredService<DemoDbContext>());
    }
}
