using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Demo.Data;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.PlatformAuth;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Access;
using Demo.Platform.Audit;
using Demo.Platform.Errors;
using Demo.Platform.Menus;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Menus;

/// <summary>Editing the menu every store shares (D9.3): categories, items and modifier groups in the back office.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class MenuEditingTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string MenuPath = "/api/backoffice/menu";
    private const string Categories = $"{MenuPath}/categories";
    private const string Items = $"{MenuPath}/items";
    private const string Presets = $"{MenuPath}/preset-dishes";
    private const string FromPreset = $"{Items}/from-preset";
    private const string Groups = $"{MenuPath}/modifier-groups";

    private readonly string _host = $"m-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private readonly string _ownerEmail = SignInRows.NewEmail("owner");
    private Guid _tenant;
    private HttpClient _owner = null!;
    private Guid _food;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "menu-edit");
        await TenantRows.AddHostAsync(sql, _tenant, _host);
        await TenantRows.AddStoreAsync(sql, _tenant, "main");
        await TenantRows.ProvisionMenuAsync(sql, _tenant);
        await SignInRows.AddOwnerAsync(sql, _tenant, await SignInRows.AddAccountAsync(sql, _ownerEmail, _password));
        _owner = await SignedInAsync(_ownerEmail);
        _food = await InTenantAsync(db => db.TaxCategories
            .Where(category => category.Kind == Platform.Taxes.TaxCategoryKind.PreparedFood).Select(category => category.Id).SingleAsync(Ct));
    }

    public ValueTask DisposeAsync()
    {
        _owner.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task A_menu_is_built_and_read_back_in_order()
    {
        var starters = await CreatedAsync(Categories, new { name = " Starters " });
        var mains = await CreatedAsync(Categories, new { name = "Mains" });
        var side = await CreatedAsync(Groups, Group("Choose a side", 1, 1, Option("Fries", isDefault: true), Option("Onion rings", 200)));
        var burger = await CreatedAsync(Items, Item("Burger", 1450, [Id(mains)], [new { modifierGroupId = Id(side), maxSelections = 2 }]) with
        {
            Description = " Two patties. ",
            DietaryTags = ["spicy", "containsNuts"],
        });
        await CreatedAsync(Items, Item("Chowder", 850, [Id(starters), Id(mains)]));

        var menu = await MenuAsync();

        menu.GetProperty("currency").GetString().ShouldBe("USD");
        menu.GetProperty("canChange").GetBoolean().ShouldBeTrue();
        menu.GetProperty("readOnlyReason").ValueKind.ShouldBe(JsonValueKind.Null);
        menu.GetProperty("textLocked").GetBoolean().ShouldBeFalse();
        menu.GetProperty("taxCategories").EnumerateArray().Select(category => category.GetProperty("kind").GetString())
            .ShouldBe(["preparedFood", "softDrink", "nonTaxable"]);
        Names(menu, "categories").ShouldBe(["Starters", "Mains"]);
        Names(menu, "items").ShouldBe(["Burger", "Chowder"]);
        var read = Find(menu, "items", burger);
        read.GetProperty("description").GetString().ShouldBe("Two patties.");
        read.GetProperty("basePrice").GetProperty("amount").GetInt64().ShouldBe(1450);
        read.GetProperty("basePrice").GetProperty("currency").GetString().ShouldBe("USD");
        read.GetProperty("taxCategoryId").GetGuid().ShouldBe(_food);
        read.GetProperty("dietaryTags").EnumerateArray().Select(tag => tag.GetString()).ShouldBe(["containsNuts", "spicy"]);
        Guids(read, "categoryIds").ShouldBe([Id(mains)]);
        var link = read.GetProperty("modifierGroups").EnumerateArray().ShouldHaveSingleItem();
        link.GetProperty("modifierGroupId").GetGuid().ShouldBe(Id(side));
        link.GetProperty("maxSelections").GetInt32().ShouldBe(2);
        link.GetProperty("minSelections").ValueKind.ShouldBe(JsonValueKind.Null);
        CategoryItems(menu, Id(mains))[0].ShouldBe(Id(burger));
        CategoryItems(menu, Id(mains)).Count.ShouldBe(2);
        Names(Find(menu, "modifierGroups", side), "options").ShouldBe(["Fries", "Onion rings"]);
        read.GetProperty("etag").GetString().ShouldBe(Etag(burger));
        (await ActionsAsync()).ShouldBe(
            ["category.created", "modifierGroup.created", "modifierOption.created", "menuItem.created", "categoryItem.created", "menuItemModifierGroup.created"],
            ignoreOrder: true);
    }

    [Fact]
    public async Task A_category_is_renamed_with_its_etag()
    {
        var category = await CreatedAsync(Categories, new { name = "Mains" });

        using var missing = await SendAsync(HttpMethod.Put, Categories, category, null, new { name = "Dinner" });
        using var changed = await SendAsync(HttpMethod.Put, Categories, category, Etag(category), new { name = "Dinner" });
        using var stale = await SendAsync(HttpMethod.Put, Categories, category, Etag(category), new { name = "Lunch" });
        using var blank = await PostAsync(Categories, new { name = " " });

        await ShouldBeProblemAsync(missing, HttpStatusCode.PreconditionRequired, ErrorCatalogue.PreconditionRequired);
        changed.StatusCode.ShouldBe(HttpStatusCode.OK);
        changed.Headers.ETag!.ToString().ShouldNotBe(Etag(category));
        await ShouldBeProblemAsync(stale, HttpStatusCode.PreconditionFailed, ErrorCatalogue.PreconditionFailed);
        await ShouldRefuseAsync(blank, "Name");
        Names(await MenuAsync(), "categories").ShouldBe(["Dinner"]);
    }

    [Fact]
    public async Task Categories_and_the_items_in_one_are_put_in_order()
    {
        var first = Id(await CreatedAsync(Categories, new { name = "First" }));
        var second = Id(await CreatedAsync(Categories, new { name = "Second" }));
        var a = Id(await CreatedAsync(Items, Item("A", 100, [first])));
        var b = Id(await CreatedAsync(Items, Item("B", 100, [first])));
        var elsewhere = Id(await CreatedAsync(Items, Item("C", 100, [second])));

        using var categories = await OrderCategoriesAsync(second, first);
        using var items = await OrderItemsAsync(first, b, a);
        using var missingOne = await OrderCategoriesAsync(second);
        using var twice = await OrderCategoriesAsync(second, second);
        using var foreign = await OrderItemsAsync(first, a, b, elsewhere);
        using var none = await OrderAsync($"{MenuPath}/category-order", CategoryOrderEtag(await MenuAsync()), new { });

        categories.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        items.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        foreach (var refused in (HttpResponseMessage[])[missingOne, twice, foreign])
        {
            await ShouldBeProblemAsync(refused, HttpStatusCode.Conflict, ErrorCatalogue.Conflict);
        }

        await ShouldRefuseAsync(none, "CategoryIds");
        var menu = await MenuAsync();
        Names(menu, "categories").ShouldBe(["Second", "First"]);
        CategoryItems(menu, first).ShouldBe([b, a]);
        (await ActionsAsync()).ShouldContain("categoryItem.updated");
    }

    [Fact]
    public async Task An_order_made_on_an_older_one_is_refused_and_changes_nothing()
    {
        var first = Id(await CreatedAsync(Categories, new { name = "First" }));
        var second = Id(await CreatedAsync(Categories, new { name = "Second" }));
        var a = Id(await CreatedAsync(Items, Item("A", 100, [first])));
        var b = Id(await CreatedAsync(Items, Item("B", 100, [first])));
        var c = Id(await CreatedAsync(Items, Item("C", 100, [first])));
        var opened = await MenuAsync();
        var itemsPath = $"{Categories}/{first}/item-order";

        using var theirs = await OrderCategoriesAsync(second, first);
        using var theirItems = await OrderItemsAsync(first, c, a, b);
        using var stale = await OrderAsync($"{MenuPath}/category-order", CategoryOrderEtag(opened), new { categoryIds = new[] { first, second } });
        using var staleItems = await OrderAsync(itemsPath, ItemOrderEtag(opened, first), new { itemIds = new[] { b, a, c } });
        using var noEtag = await OrderAsync($"{MenuPath}/category-order", null, new { categoryIds = new[] { first, second } });
        using var noItemEtag = await OrderAsync(itemsPath, null, new { itemIds = new[] { b, a, c } });

        theirs.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        theirItems.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await ShouldBeProblemAsync(stale, HttpStatusCode.PreconditionFailed, ErrorCatalogue.PreconditionFailed);
        await ShouldBeProblemAsync(staleItems, HttpStatusCode.PreconditionFailed, ErrorCatalogue.PreconditionFailed);
        await ShouldBeProblemAsync(noEtag, HttpStatusCode.PreconditionRequired, ErrorCatalogue.PreconditionRequired);
        await ShouldBeProblemAsync(noItemEtag, HttpStatusCode.PreconditionRequired, ErrorCatalogue.PreconditionRequired);
        var menu = await MenuAsync();
        Names(menu, "categories").ShouldBe(["Second", "First"]);
        CategoryItems(menu, first).ShouldBe([c, a, b]);
    }

    [Fact]
    public async Task Archiving_an_older_copy_is_refused()
    {
        var mains = await CreatedAsync(Categories, new { name = "Mains" });
        var side = await CreatedAsync(Groups, Group("Side", 0, 1, Option("Fries")));
        var soup = await CreatedAsync(Items, Item("Soup", 700, []));
        using var renamed = await SendAsync(HttpMethod.Put, Categories, mains, Etag(mains), new { name = "Large plates" });
        using var regrouped = await SendAsync(HttpMethod.Put, Groups, side, Etag(side), Group("Sides", 0, 1, Option("Fries", id: OptionIds(side)[0])));
        using var priced = await SendAsync(HttpMethod.Put, Items, soup, Etag(soup), Item("Soup", 750, []));
        foreach (var change in (HttpResponseMessage[])[renamed, regrouped, priced])
        {
            change.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        using var category = await SendAsync(HttpMethod.Delete, Categories, mains, Etag(mains));
        using var group = await SendAsync(HttpMethod.Delete, Groups, side, Etag(side));
        using var item = await SendAsync(HttpMethod.Delete, Items, soup, Etag(soup));

        foreach (var refused in (HttpResponseMessage[])[category, group, item])
        {
            await ShouldBeProblemAsync(refused, HttpStatusCode.PreconditionFailed, ErrorCatalogue.PreconditionFailed);
        }

        var menu = await MenuAsync();
        Names(menu, "categories").ShouldBe(["Large plates"]);
        Names(menu, "modifierGroups").ShouldBe(["Sides"]);
        Names(menu, "items").ShouldBe(["Soup"]);
    }

    [Fact]
    public async Task An_item_moves_between_categories_and_keeps_its_place_in_the_others()
    {
        var mains = Id(await CreatedAsync(Categories, new { name = "Mains" }));
        var specials = Id(await CreatedAsync(Categories, new { name = "Specials" }));
        var soup = await CreatedAsync(Items, Item("Soup", 700, [mains]));
        var pie = await CreatedAsync(Items, Item("Pie", 900, [mains]));

        using var moved = await SendAsync(HttpMethod.Put, Items, soup, Etag(soup), Item("Soup", 750, [specials, mains]));
        using var stale = await SendAsync(HttpMethod.Put, Items, soup, Etag(soup), Item("Soup", 100, []));
        using var left = await SendAsync(HttpMethod.Put, Items, pie, Etag(pie), Item("Pie", 900, [specials]));

        moved.StatusCode.ShouldBe(HttpStatusCode.OK);
        left.StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldBeProblemAsync(stale, HttpStatusCode.PreconditionFailed, ErrorCatalogue.PreconditionFailed);
        var menu = await MenuAsync();
        CategoryItems(menu, mains).ShouldBe([Id(soup)]);
        CategoryItems(menu, specials).ShouldBe([Id(soup), Id(pie)]);
        var read = Find(menu, "items", soup);
        read.GetProperty("basePrice").GetProperty("amount").GetInt64().ShouldBe(750);
        read.GetProperty("etag").GetString().ShouldBe(moved.Headers.ETag!.ToString());
    }

    [Fact]
    public async Task Changing_only_an_items_links_gives_it_a_new_etag()
    {
        var mains = Id(await CreatedAsync(Categories, new { name = "Mains" }));
        var soup = await CreatedAsync(Items, Item("Soup", 700, []));

        using var linked = await SendAsync(HttpMethod.Put, Items, soup, Etag(soup), Item("Soup", 700, [mains]));
        using var stale = await SendAsync(HttpMethod.Put, Items, soup, Etag(soup), Item("Soup", 700, []));

        linked.StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldBeProblemAsync(stale, HttpStatusCode.PreconditionFailed, ErrorCatalogue.PreconditionFailed);
    }

    [Fact]
    public async Task An_items_modifier_groups_are_reordered_and_changed()
    {
        var side = Id(await CreatedAsync(Groups, Group("Side", 0, 1, Option("Fries"))));
        var sauce = Id(await CreatedAsync(Groups, Group("Sauce", 0, 2, Option("Ranch"), Option("Honey"))));
        var burger = await CreatedAsync(Items, Item("Burger", 700, [], [new { modifierGroupId = side }, new { modifierGroupId = sauce }]));

        using var changed = await SendAsync(HttpMethod.Put, Items, burger, Etag(burger),
            Item("Burger", 700, [], [new { modifierGroupId = sauce, minSelections = 1 }, new { modifierGroupId = side }]));
        using var twice = await SendAsync(HttpMethod.Put, Items, burger, changed.Headers.ETag!.ToString(),
            Item("Burger", 700, [], [new { modifierGroupId = sauce }, new { modifierGroupId = sauce }]));

        changed.StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldRefuseAsync(twice, "ModifierGroups[1].ModifierGroupId");
        var links = Find(await MenuAsync(), "items", burger).GetProperty("modifierGroups").EnumerateArray().ToList();
        links.Select(link => link.GetProperty("modifierGroupId").GetGuid()).ShouldBe([sauce, side]);
        links[0].GetProperty("minSelections").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task A_modifier_group_is_saved_with_its_options_under_one_etag()
    {
        var group = await CreatedAsync(Groups, Group("Sauce", 0, null, Option("Buffalo"), Option("Ranch", 50), Option("Honey", 25)));
        var options = OptionIds(group);
        var change = Group("Sauce", 0, null, Option("Ranch dressing", 75, id: options[1]), Option("Buffalo", id: options[0]), Option("Garlic"));

        using var changed = await SendAsync(HttpMethod.Put, Groups, group, Etag(group), change);
        using var stale = await SendAsync(HttpMethod.Put, Groups, group, Etag(group), change);
        using var unknownOption = await SendAsync(HttpMethod.Put, Groups, group, changed.Headers.ETag!.ToString(), Group("Sauce", 0, null, Option("X", id: Guid.NewGuid())));

        changed.StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldBeProblemAsync(stale, HttpStatusCode.PreconditionFailed, ErrorCatalogue.PreconditionFailed);
        await ShouldRefuseAsync(unknownOption, "Options[0].Id");
        var read = Find(await MenuAsync(), "modifierGroups", group);
        Names(read, "options").ShouldBe(["Ranch dressing", "Buffalo", "Garlic"]);
        OptionIds(read)[1].ShouldBe(options[0]);
        read.GetProperty("options")[0].GetProperty("priceDelta").GetProperty("amount").GetInt64().ShouldBe(75);
        (await ActionsAsync()).ShouldContain("modifierOption.archived");
    }

    [Fact]
    public async Task A_combo_is_made_of_menu_items()
    {
        var burger = await CreatedAsync(Items, Item("Burger", 1450, []));
        var main = await CreatedAsync(Groups, Group("Main", 1, 1, Option("Burger", isDefault: true) with { LinkedMenuItemId = Id(burger) }));

        var meal = await CreatedAsync(Items, Item("Burger meal", 1800, [], [new { modifierGroupId = Id(main) }]) with { Kind = "combo" });
        using var changed = await SendAsync(
            HttpMethod.Put, Items, meal, Etag(meal), Item("Burger meal", 1900, [], [new { modifierGroupId = Id(main) }]));

        changed.StatusCode.ShouldBe(HttpStatusCode.OK);
        var menu = await MenuAsync();
        Find(menu, "items", meal).GetProperty("kind").GetString().ShouldBe("combo");
        Find(menu, "items", burger).GetProperty("kind").GetString().ShouldBe("standard");
        Find(menu, "modifierGroups", main).GetProperty("options")[0].GetProperty("linkedMenuItemId").GetGuid().ShouldBe(Id(burger));
    }

    [Fact]
    public async Task What_a_combo_cant_be_made_of_is_refused()
    {
        var burger = await CreatedAsync(Items, Item("Burger", 1450, []));
        var meal = await CreatedAsync(Items, Item("Burger meal", 1800, []) with { Kind = "combo" });
        var gone = await CreatedAsync(Items, Item("Pie", 700, []));
        using var archived = await SendAsync(HttpMethod.Delete, Items, gone, Etag(gone));
        var main = await CreatedAsync(Groups, Group("Main", 1, 1, Option("Burger") with { LinkedMenuItemId = Id(burger) }));
        var side = await CreatedAsync(Groups, Group("Side", 0, 1, Option("Fries")));
        var soup = await CreatedAsync(Items, Item("Soup", 700, [], [new { modifierGroupId = Id(side) }]));
        var fries = Option("Fries", id: OptionIds(side)[0]);

        using var combo = await PostAsync(Groups, Group("Main", 1, 1, Option("Meal") with { LinkedMenuItemId = Id(meal) }));
        using var archivedPart = await PostAsync(Groups, Group("Main", 1, 1, Option("Pie") with { LinkedMenuItemId = Id(gone) }));
        using var twoCategories = await PostAsync(Groups, Group("Main", 1, 1, Option("Burger") with { LinkedMenuItemId = Id(burger), TaxCategoryId = _food }));
        using var onStandard = await PostAsync(Items, Item("Pasta", 1200, [], [new { modifierGroupId = Id(main) }]));
        using var usedByStandard = await SendAsync(HttpMethod.Put, Groups, side, Etag(side), Group("Side", 0, 1, fries with { LinkedMenuItemId = Id(burger) }));
        using var otherKind = await SendAsync(HttpMethod.Put, Items, soup, Etag(soup), Item("Soup", 700, []) with { Kind = "combo" });

        await ShouldRefuseAsync(combo, "Options[0].LinkedMenuItemId");
        await ShouldRefuseAsync(archivedPart, "Options[0].LinkedMenuItemId");
        await ShouldRefuseAsync(twoCategories, "Options[0].TaxCategoryId");
        await ShouldRefuseAsync(onStandard, "ModifierGroups[0]");
        await ShouldRefuseAsync(usedByStandard, "Options[0].LinkedMenuItemId");
        await ShouldRefuseAsync(otherKind, "Kind");
        using var toStandard = await SendAsync(HttpMethod.Put, Items, meal, Etag(meal), Item("Burger meal", 1800, []) with { Kind = "standard" });
        await ShouldRefuseAsync(toStandard, "Kind");
    }

    [Fact]
    public async Task An_item_is_offered_as_a_meal_until_the_combo_is_archived()
    {
        var burger = await CreatedAsync(Items, Item("Burger", 1450, []));
        var main = await CreatedAsync(Groups, Group("Main", 1, 1, Option("Burger") with { LinkedMenuItemId = Id(burger) }));
        var meal = await CreatedAsync(Items, Item("Burger meal", 1800, [], [new { modifierGroupId = Id(main) }]) with { Kind = "combo" });

        using var changed = await SendAsync(HttpMethod.Put, Items, burger, Etag(burger), Item("Burger", 1450, []) with { MealUpgradeComboId = Id(meal) });

        changed.StatusCode.ShouldBe(HttpStatusCode.OK, await changed.Content.ReadAsStringAsync(Ct));
        var saved = Find(await MenuAsync(), "items", burger);
        saved.GetProperty("mealUpgradeComboId").GetGuid().ShouldBe(Id(meal));
        using var archived = await SendAsync(HttpMethod.Delete, Items, meal, Etag(meal));
        archived.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var after = Find(await MenuAsync(), "items", burger);
        after.GetProperty("mealUpgradeComboId").ValueKind.ShouldBe(JsonValueKind.Null);
        Etag(after).ShouldNotBe(Etag(saved));
    }

    [Fact]
    public async Task Only_a_combo_with_the_item_in_it_can_be_its_meal()
    {
        var burger = await CreatedAsync(Items, Item("Burger", 1450, []));
        var soup = await CreatedAsync(Items, Item("Soup", 700, []));
        var main = await CreatedAsync(Groups, Group("Main", 1, 1, Option("Burger") with { LinkedMenuItemId = Id(burger) }));
        var dip = await CreatedAsync(Groups, Group("Dip", 0, 1, Option("Mayo")));
        var meal = await CreatedAsync(Items, Item("Burger meal", 1800, [], [new { modifierGroupId = Id(main) }, new { modifierGroupId = Id(dip) }]) with { Kind = "combo" });

        using var notInIt = await SendAsync(HttpMethod.Put, Items, soup, Etag(soup), Item("Soup", 700, []) with { MealUpgradeComboId = Id(meal) });
        using var notACombo = await SendAsync(HttpMethod.Put, Items, burger, Etag(burger), Item("Burger", 1450, []) with { MealUpgradeComboId = Id(soup) });
        using var unknown = await SendAsync(HttpMethod.Put, Items, burger, Etag(burger), Item("Burger", 1450, []) with { MealUpgradeComboId = Guid.NewGuid() });
        using var added = await PostAsync(Items, Item("Pie", 700, []) with { MealUpgradeComboId = Id(meal) });
        using var ofACombo = await SendAsync(
            HttpMethod.Put, Items, meal, Etag(meal), Item("Burger meal", 1800, [], [new { modifierGroupId = Id(main) }]) with { MealUpgradeComboId = Id(meal) });

        foreach (var refused in new[] { notInIt, notACombo, unknown, added, ofACombo })
        {
            await ShouldRefuseAsync(refused, "MealUpgradeComboId");
        }
    }

    [Fact]
    public async Task A_group_can_still_be_changed_after_one_of_its_items_was_archived()
    {
        var cola = await CreatedAsync(Items, Item("Cola", 300, []));
        var drink = await CreatedAsync(Groups, Group("Drink", 1, 1, Option("Cola") with { LinkedMenuItemId = Id(cola) }, Option("Water")));
        using var archived = await SendAsync(HttpMethod.Delete, Items, cola, Etag(cola));
        var (kept, water) = (Option("Cola", 50, id: OptionIds(drink)[0]) with { LinkedMenuItemId = Id(cola) }, Option("Water", id: OptionIds(drink)[1]));

        using var changed = await SendAsync(HttpMethod.Put, Groups, drink, Etag(drink), Group("Drink", 1, 1, kept, water));
        using var linkedAnew = await SendAsync(
            HttpMethod.Put, Groups, drink, changed.Headers.ETag!.ToString(), Group("Drink", 1, 1, kept, water with { LinkedMenuItemId = Id(cola) }));

        changed.StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldRefuseAsync(linkedAnew, "Options[1].LinkedMenuItemId");
    }

    [Fact]
    public async Task Archiving_takes_a_row_off_the_menu_with_its_links()
    {
        var mains = await CreatedAsync(Categories, new { name = "Mains" });
        var side = await CreatedAsync(Groups, Group("Side", 0, 1, Option("Fries")));
        var burger = await CreatedAsync(Items, Item("Burger", 1450, [Id(mains)], [new { modifierGroupId = Id(side) }]));
        var soup = await CreatedAsync(Items, Item("Soup", 700, [Id(mains)]));

        using var noEtag = await SendAsync(HttpMethod.Delete, Items, soup, null);
        using var item = await SendAsync(HttpMethod.Delete, Items, soup, Etag(soup));
        using var again = await SendAsync(HttpMethod.Delete, Items, soup, Etag(soup));
        using var group = await SendAsync(HttpMethod.Delete, Groups, side, Etag(side));
        using var category = await SendAsync(HttpMethod.Delete, Categories, mains, Etag(mains));

        await ShouldBeProblemAsync(noEtag, HttpStatusCode.PreconditionRequired, ErrorCatalogue.PreconditionRequired);
        item.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await ShouldBeProblemAsync(again, HttpStatusCode.NotFound, ErrorCatalogue.NotFound);
        group.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        category.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var menu = await MenuAsync();
        Names(menu, "categories").ShouldBeEmpty();
        Names(menu, "modifierGroups").ShouldBeEmpty();
        Names(menu, "items").ShouldBe(["Burger"]);
        Guids(Find(menu, "items", burger), "categoryIds").ShouldBeEmpty();
        Find(menu, "items", burger).GetProperty("modifierGroups").GetArrayLength().ShouldBe(0);
        string[] expected = ["menuItem.archived", "modifierGroup.archived", "category.archived", "categoryItem.deleted", "menuItemModifierGroup.deleted"];
        expected.Except(await ActionsAsync()).ShouldBeEmpty();
        (await InTenantAsync(db => db.MenuItems.IncludeArchived().CountAsync(Ct))).ShouldBe(2);
    }

    [Theory]
    [InlineData("""{ "name": " " }""", "Name")]
    [InlineData("""{ "name": "Soup\nof the day" }""", "Name")]
    [InlineData("""{ "description": "too long" }""", "Description")]
    [InlineData("""{ "basePrice": null }""", "BasePrice")]
    [InlineData("""{ "basePrice": { "amount": -1, "currency": "USD" } }""", "BasePrice")]
    [InlineData("""{ "basePrice": { "amount": 1000001, "currency": "USD" } }""", "BasePrice")]
    [InlineData("""{ "basePrice": { "amount": 100, "currency": "AUD" } }""", "BasePrice")]
    [InlineData("""{ "taxCategoryId": "00000000-0000-0000-0000-000000000001" }""", "TaxCategoryId")]
    [InlineData("""{ "categoryIds": ["00000000-0000-0000-0000-000000000001"] }""", "CategoryIds")]
    [InlineData("""{ "modifierGroups": [null] }""", "ModifierGroups")]
    [InlineData("""{ "modifierGroups": [{ "modifierGroupId": "00000000-0000-0000-0000-000000000001" }] }""", "ModifierGroups[0].ModifierGroupId")]
    public async Task An_item_outside_the_rules_is_refused_by_field(string change, string field)
    {
        var body = JsonSerializer.SerializeToNode(WithFood(Item("Soup", 700, [])), JsonSerializerOptions.Web)!.AsObject();
        foreach (var (name, value) in JsonNode.Parse(change)!.AsObject())
        {
            body[name] = name == "description" ? new string('x', MenuItem.MaxDescriptionLength + 1) : value?.DeepClone();
        }

        using var response = await PostAsync(Items, body);

        await ShouldRefuseAsync(response, field);
    }

    [Fact]
    public async Task A_modifier_group_nobody_could_answer_is_refused()
    {
        using var empty = await PostAsync(Groups, Group("Side", 0, 1));
        using var tooMany = await PostAsync(Groups, Group("Side", 3, null, Option("A"), Option("B")));
        using var crossed = await PostAsync(Groups, Group("Side", 2, 1, Option("A"), Option("B")));
        using var defaults = await PostAsync(Groups, Group("Side", 0, 1, Option("A", isDefault: true), Option("B", isDefault: true)));
        using var option = await PostAsync(Groups, Group("Side", 0, 1, Option("A\u0007"), Option(" ")));
        using var price = await PostAsync(Groups, Group("Side", 0, 1, Option("A", -5)));
        using var free = await PostAsync(Groups, Group("Side", 0, 1, Option("A")) with { FreeSelections = 2 });
        using var none = await PostAsync(Groups, Group("Side", 0, 0, Option("A")));
        using var countless = await PostAsync(Groups, Group("Side", 0, 1000, Option("A")));
        using var longKitchen = await PostAsync(Groups, Group("Side", 0, 1, Option("A")) with { KitchenName = new string('x', ModifierGroup.MaxNameLength + 1) });
        using var linesInKitchen = await PostAsync(Groups, Group("Side", 0, 1, Option("A")) with { KitchenName = "Side\nX" });
        using var hole = await PostAsync(Groups, new { name = "Side", minSelections = 0, options = new object?[] { null } });

        await ShouldRefuseAsync(hole, "Options");
        await ShouldRefuseAsync(none, "MaxSelections");
        await ShouldRefuseAsync(countless, "MaxSelections");
        await ShouldRefuseAsync(longKitchen, "KitchenName");
        await ShouldRefuseAsync(linesInKitchen, "KitchenName");
        await ShouldRefuseAsync(empty, "Options");
        await ShouldRefuseAsync(tooMany, "MinSelections");
        await ShouldRefuseAsync(crossed, "MaxSelections");
        await ShouldRefuseAsync(defaults, "Options");
        await ShouldRefuseAsync(option, "Options[0].Name", "Options[1].Name");
        await ShouldRefuseAsync(price, "Options[0].PriceDelta");
        await ShouldRefuseAsync(free, "FreeSelections");
    }

    [Fact]
    public async Task An_items_own_limits_and_its_groups_limits_must_fit_together()
    {
        var side = await CreatedAsync(Groups, Group("Side", 0, 2, Option("A"), Option("B"), Option("C")));
        using var impossible = await PostAsync(Items, Item("Soup", 700, [], [new { modifierGroupId = Id(side), minSelections = 3 }]));
        await CreatedAsync(Items, Item("Burger", 700, [], [new { modifierGroupId = Id(side), maxSelections = 1 }]));

        using var raised = await SendAsync(HttpMethod.Put, Groups, side, Etag(side), Group("Side", 2, 2, Option("A"), Option("B")));

        await ShouldRefuseAsync(impossible, "ModifierGroups[0].MinSelections");
        await ShouldRefuseAsync(raised, "MinSelections");
        (await BodyAsync(raised)).GetProperty("errors").GetProperty("MinSelections")[0].GetString()
            .ShouldBe("This doesn't fit Burger's own limits for the group. Change them first.");
    }

    [Fact]
    public async Task The_menu_has_room_for_10_categories_and_50_items_even_when_added_at_once()
    {
        await InTenantAsync(async db =>
        {
            var menuId = await db.Menus.Select(menu => menu.Id).SingleAsync(Ct);
            db.Categories.AddRange(Enumerable.Range(0, 9).Select(index => new Category { MenuId = menuId, Name = $"C{index}", SortOrder = index }));
            db.MenuItems.AddRange(Enumerable.Range(0, 49).Select(index => new MenuItem { Name = $"I{index}", BasePrice = 1m, TaxCategoryId = _food }));
            return await db.SaveChangesAsync(Ct);
        });

        var categories = await Task.WhenAll(Enumerable.Range(0, 3).Select(index => PostAsync(Categories, new { name = $"Last {index}" })));
        var items = await Task.WhenAll(Enumerable.Range(0, 3).Select(index => PostAsync(Items, Item($"Last {index}", 100, []))));

        foreach (var answers in (HttpResponseMessage[][])[categories, items])
        {
            answers.Count(answer => answer.StatusCode == HttpStatusCode.Created).ShouldBe(1);
            foreach (var refused in answers.Where(answer => answer.StatusCode != HttpStatusCode.Created))
            {
                await ShouldBeProblemAsync(refused, HttpStatusCode.Conflict, ErrorCatalogue.MenuLimitReached);
            }
        }
    }

    [Fact]
    public async Task Reading_needs_menus_read_and_changing_needs_menus_write_in_every_store()
    {
        var category = await CreatedAsync(Categories, new { name = "Mains" });
        using var reader = await MemberAsync(allStores: true, Permissions.Menus.Read);
        using var stranger = await MemberAsync(allStores: true, Permissions.Orders.Read);
        using var oneStore = await MemberAsync(allStores: false, Permissions.Menus.Read, Permissions.Menus.Write);

        using var strangerRead = await stranger.GetAsync(MenuPath, Ct);
        using var readerWrite = await reader.PostAsJsonAsync(Categories, new { name = "X" }, Ct);
        using var oneStoreWrite = await SendAsync(HttpMethod.Put, Categories, category, Etag(category), new { name = "X" }, oneStore);

        var readerMenu = await MenuAsync(reader);
        readerMenu.GetProperty("canChange").GetBoolean().ShouldBeFalse();
        readerMenu.GetProperty("readOnlyReason").GetString().ShouldBe("Your role can't change the menu.");
        var oneStoreMenu = await MenuAsync(oneStore);
        Names(oneStoreMenu, "categories").ShouldBe(["Mains"]);
        oneStoreMenu.GetProperty("canChange").GetBoolean().ShouldBeFalse();
        oneStoreMenu.GetProperty("readOnlyReason").GetString().ShouldBe("The menu covers every store, and you work in only some of them.");
        await ShouldBeProblemAsync(strangerRead, HttpStatusCode.Forbidden, ErrorCatalogue.PermissionDenied);
        await ShouldBeProblemAsync(readerWrite, HttpStatusCode.Forbidden, ErrorCatalogue.PermissionDenied);
        await ShouldBeProblemAsync(oneStoreWrite, HttpStatusCode.Forbidden, ErrorCatalogue.AllStoresRequired);
    }

    [Fact]
    public async Task A_shared_demo_restaurant_keeps_its_text_and_changes_the_rest()
    {
        var first = await CreatedAsync(Categories, new { name = "First" });
        var second = await CreatedAsync(Categories, new { name = "Second" });
        var side = await CreatedAsync(Groups, Group("Side", 0, 2, Option("Fries"), Option("Rings", 100)));
        var fries = Option("Fries", id: OptionIds(side)[0]);
        var rings = Option("Rings", 100, id: OptionIds(side)[1]);
        var soup = await CreatedAsync(Items, Item("Soup", 700, [Id(first)]) with { Description = "Hot." });
        var starter = await CreatedAsync(Groups, Group("Starter", 1, 1, Option("Soup") with { LinkedMenuItemId = Id(soup) }));
        var pie = await CreatedAsync(Items, Item("Pie", 700, [Id(first)]));
        await TenantRows.MarkSeededAsync(sql, _tenant);

        var menu = await MenuAsync();
        HttpResponseMessage[] refused =
        [
            await PostAsync(Categories, new { name = "New" }),
            await PostAsync(Items, Item("New", 100, [])),
            await PostAsync(Groups, Group("New", 0, 1, Option("A"))),
            await SendAsync(HttpMethod.Put, Categories, first, Etag(first), new { name = "Rude" }),
            await SendAsync(HttpMethod.Put, Items, soup, Etag(soup), Item("Rude", 700, []) with { Description = "Hot." }),
            await SendAsync(HttpMethod.Put, Items, soup, Etag(soup), Item("Soup", 700, []) with { Description = "Rude" }),
            await SendAsync(HttpMethod.Put, Groups, side, Etag(side), Group("Rude", 0, 2, fries, rings)),
            await SendAsync(HttpMethod.Put, Groups, side, Etag(side), Group("Side", 0, 2, fries, rings) with { KitchenName = "Rude" }),
            await SendAsync(HttpMethod.Put, Groups, side, Etag(side), Group("Side", 0, 2, fries with { Name = "Rude" }, rings)),
            await SendAsync(HttpMethod.Put, Groups, side, Etag(side), Group("Side", 0, 2, fries, rings, Option("Rude"))),
            await SendAsync(HttpMethod.Put, Groups, side, Etag(side), Group("Side", 0, 2, fries)),
            await SendAsync(HttpMethod.Put, Groups, starter, Etag(starter), Group("Starter", 1, 1, Option("Soup", id: OptionIds(starter)[0]))),
            await SendAsync(HttpMethod.Delete, Categories, first, Etag(first)),
            await SendAsync(HttpMethod.Delete, Groups, side, Etag(side)),
        ];
        using var price = await SendAsync(HttpMethod.Put, Items, soup, Etag(soup), Item("Soup", 850, [Id(second)]) with { Description = "Hot." });
        using var optionPrice = await SendAsync(HttpMethod.Put, Groups, side, Etag(side), Group("Side", 0, 2, Option("Rings", 150, id: rings.Id), fries));
        using var archived = await SendAsync(HttpMethod.Delete, Items, pie, Etag(pie));
        using var order = await OrderCategoriesAsync(Id(second), Id(first));

        menu.GetProperty("canChange").GetBoolean().ShouldBeTrue();
        menu.GetProperty("textLocked").GetBoolean().ShouldBeTrue();
        foreach (var response in refused)
        {
            await ShouldBeProblemAsync(response, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked);
            response.Dispose();
        }

        price.StatusCode.ShouldBe(HttpStatusCode.OK);
        optionPrice.StatusCode.ShouldBe(HttpStatusCode.OK);
        archived.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        order.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task A_shared_demo_restaurants_combos_keep_what_they_are_made_of()
    {
        var cola = await CreatedAsync(Items, Item("Cola", 300, []));
        var gone = await CreatedAsync(Items, Item("Old cola", 300, []));
        var drink = await CreatedAsync(Groups, Group("Drink", 1, 1, Option("Cola") with { LinkedMenuItemId = Id(cola) }, Option("Old cola") with { LinkedMenuItemId = Id(gone) }));
        var meal = await CreatedAsync(Items, Item("Meal", 1800, [], [new { modifierGroupId = Id(drink) }]) with { Kind = "combo" });
        using var archived = await SendAsync(HttpMethod.Delete, Items, gone, Etag(gone));
        archived.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await TenantRows.MarkSeededAsync(sql, _tenant);
        OptionBody Saved(int index, string name, JsonElement item, long price) =>
            Option(name, price, id: OptionIds(drink)[index]) with { LinkedMenuItemId = Id(item) };

        using var price = await SendAsync(HttpMethod.Put, Groups, drink, Etag(drink), Group("Drink", 1, 1, Saved(0, "Cola", cola, 50), Saved(1, "Old cola", gone, 0)));
        using var mealPrice = await SendAsync(HttpMethod.Put, Items, meal, Etag(meal), Item("Meal", 1900, [], [new { modifierGroupId = Id(drink) }]));
        var newer = mealPrice.Headers.ETag!.ToString();
        HttpResponseMessage[] refused =
        [
            await SendAsync(HttpMethod.Put, Items, meal, newer, Item("Meal", 1900, [])),
            await SendAsync(HttpMethod.Delete, Items, meal, newer),
            await SendAsync(HttpMethod.Delete, Items, cola, Etag(cola)),
        ];

        price.StatusCode.ShouldBe(HttpStatusCode.OK, await price.Content.ReadAsStringAsync(Ct));
        mealPrice.StatusCode.ShouldBe(HttpStatusCode.OK);
        foreach (var response in refused)
        {
            await ShouldBeProblemAsync(response, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked);
            response.Dispose();
        }
    }

    [Fact]
    public async Task A_support_session_changes_prices_but_not_a_shared_restaurants_text()
    {
        var category = await CreatedAsync(Categories, new { name = "Mains" });
        var soup = await CreatedAsync(Items, Item("Soup", 700, [Id(category)]));
        await TenantRows.MarkSeededAsync(sql, _tenant);
        await using var api = sql.Api.WithWebHostBuilder(builder => builder.UseSetting("Demo:Enabled", "true"));
        var email = SignInRows.NewEmail("staff");
        var (key, _) = await PlatformRows.AddMfaAsync(sql, await PlatformRows.AddStaffAsync(sql, email, _password));
        using var admin = PlatformRows.Browser(api);
        await PlatformRows.SignedInAsync(admin, email, _password, SignInRows.CodeFor(key, DateTimeOffset.UtcNow));
        using var started = await admin.PostAsJsonAsync("/api/platform/support-sessions", new { tenantId = _tenant, reason = "Ticket 2001" }, Ct);
        var session = Id(await BodyAsync(started));
        using var handoff = await admin.PostAsync($"/api/platform/support-sessions/{session}/handoff", null, Ct);
        var code = new Uri((await BodyAsync(handoff)).GetProperty("url").GetString()!).Fragment["#code=".Length..];
        using var support = SignInRows.Browser(api, _host);
        (await support.PostAsJsonAsync("/api/auth/support", new { code }, Ct)).Dispose();

        var looking = await MenuAsync(support);
        using var allowed = await admin.PostAsJsonAsync($"/api/platform/support-sessions/{session}/allow-changes", new { reason = "The owner asked" }, Ct);
        var changing = await MenuAsync(support);
        using var price = await SendAsync(HttpMethod.Put, Items, soup, Etag(soup), Item("Soup", 850, [Id(category)]), support);
        using var renamed = await SendAsync(HttpMethod.Put, Categories, category, Etag(category), new { name = "Rude" }, support);
        using var added = await support.PostAsJsonAsync(Categories, new { name = "Rude" }, Ct);

        looking.GetProperty("canChange").GetBoolean().ShouldBeFalse();
        looking.GetProperty("readOnlyReason").GetString().ShouldBe("This support session can only look.");
        allowed.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        changing.GetProperty("canChange").GetBoolean().ShouldBeTrue();
        changing.GetProperty("textLocked").GetBoolean().ShouldBeTrue();
        price.StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldBeProblemAsync(renamed, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked);
        await ShouldBeProblemAsync(added, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked);
    }

    [Fact]
    public async Task A_shared_demo_restaurant_adds_items_from_the_preset_dishes()
    {
        var mains = await CreatedAsync(Categories, new { name = "Mains" });
        await TenantRows.MarkSeededAsync(sql, _tenant);
        var dish = PresetDishes.All[0];

        var before = await PresetsAsync();
        var item = await CreatedAsync(FromPreset, new { presetKey = dish.Key, basePrice = Usd(1234), categoryIds = new[] { Id(mains) } });
        var after = await PresetsAsync();
        using var again = await PostAsync(FromPreset, new { presetKey = dish.Key, basePrice = Usd(1234), categoryIds = Array.Empty<Guid>() });
        using var renamed = await PostAsync(FromPreset, new { presetKey = PresetDishes.All[1].Key, basePrice = Usd(1234), categoryIds = Array.Empty<Guid>(), name = "Rude" });

        before.Count.ShouldBe(PresetDishes.All.Count);
        before.ShouldAllBe(row => !row.GetProperty("onMenu").GetBoolean());
        before[0].GetProperty("suggestedPrice").GetProperty("currency").GetString().ShouldBe("USD");
        item.GetProperty("name").GetString().ShouldBe(dish.Name);
        item.GetProperty("description").GetString().ShouldBe(dish.Description);
        item.GetProperty("basePrice").GetProperty("amount").GetInt64().ShouldBe(1234);
        CategoryItems(await MenuAsync(), Id(mains)).ShouldBe([Id(item)]);
        after.Where(row => row.GetProperty("onMenu").GetBoolean()).Select(row => row.GetProperty("key").GetString()).ShouldBe([dish.Key]);
        await ShouldBeProblemAsync(again, HttpStatusCode.Conflict, ErrorCatalogue.Conflict);
        renamed.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_preset_dish_is_added_under_the_same_rules_as_any_item()
    {
        var key = PresetDishes.All[0].Key;
        using var unknown = await PostAsync(FromPreset, new { presetKey = "gold-leaf", basePrice = Usd(100), categoryIds = Array.Empty<Guid>() });
        using var free = await PostAsync(FromPreset, new { presetKey = key, categoryIds = Array.Empty<Guid>() });
        using var lost = await PostAsync(FromPreset, new { presetKey = key, basePrice = Usd(100), categoryIds = new[] { Guid.NewGuid() } });
        using var oneStore = await MemberAsync(allStores: false, Permissions.Menus.Read, Permissions.Menus.Write);
        using var refused = await oneStore.PostAsJsonAsync(FromPreset, new { presetKey = key, basePrice = Usd(100), categoryIds = Array.Empty<Guid>() }, Ct);

        await ShouldRefuseAsync(unknown, "PresetKey");
        await ShouldRefuseAsync(free, "BasePrice");
        await ShouldRefuseAsync(lost, "CategoryIds");
        await ShouldBeProblemAsync(refused, HttpStatusCode.Forbidden, ErrorCatalogue.AllStoresRequired);
    }

    private static object Usd(long amount) => new { amount, currency = "USD" };

    private static ItemBody Item(string name, long price, Guid[] categoryIds, object[]? modifierGroups = null) =>
        new(name, null, new { amount = price, currency = "USD" }, Guid.Empty, [], categoryIds, modifierGroups ?? []);

    private static GroupBody Group(string name, int min, int? max, params OptionBody[] options) => new(name, null, min, max, 0, options);

    private static OptionBody Option(string name, long price = 0, bool isDefault = false, Guid? id = null) =>
        new(id, name, new { amount = price, currency = "USD" }, null, isDefault);

    private static Guid Id(JsonElement row) => row.GetProperty("id").GetGuid();

    private static string Etag(JsonElement row) => row.GetProperty("etag").GetString()!;

    private static List<string?> Names(JsonElement parent, string list) =>
        [.. parent.GetProperty(list).EnumerateArray().Select(row => row.GetProperty("name").GetString())];

    private static List<Guid> Guids(JsonElement parent, string list) => [.. parent.GetProperty(list).EnumerateArray().Select(value => value.GetGuid())];

    private static List<Guid> OptionIds(JsonElement group) => [.. group.GetProperty("options").EnumerateArray().Select(Id)];

    private static JsonElement Find(JsonElement menu, string list, JsonElement row) =>
        menu.GetProperty(list).EnumerateArray().Single(candidate => Id(candidate) == Id(row));

    private static List<Guid> CategoryItems(JsonElement menu, Guid categoryId) =>
        Guids(menu.GetProperty("categories").EnumerateArray().Single(category => Id(category) == categoryId), "itemIds");

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response) =>
        JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync(Ct));

    private static async Task ShouldBeProblemAsync(HttpResponseMessage response, HttpStatusCode status, ErrorDefinition error)
    {
        response.StatusCode.ShouldBe(status, await response.Content.ReadAsStringAsync(Ct));
        (await BodyAsync(response)).GetProperty("code").GetString().ShouldBe(error.Code);
    }

    private static async Task ShouldRefuseAsync(HttpResponseMessage response, params string[] fields)
    {
        await ShouldBeProblemAsync(response, HttpStatusCode.BadRequest, ErrorCatalogue.ValidationFailed);
        (await BodyAsync(response)).GetProperty("errors").EnumerateObject().Select(error => error.Name).ShouldBe(fields);
    }

    private async Task<JsonElement> MenuAsync(HttpClient? browser = null)
    {
        using var response = await (browser ?? _owner).GetAsync(MenuPath, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await BodyAsync(response);
    }

    private async Task<List<JsonElement>> PresetsAsync()
    {
        using var response = await _owner.GetAsync(Presets, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return [.. (await BodyAsync(response)).EnumerateArray()];
    }

    private async Task<JsonElement> CreatedAsync(string path, object body)
    {
        using var response = await PostAsync(path, body);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        var created = await BodyAsync(response);
        response.Headers.ETag!.ToString().ShouldBe(Etag(created));
        return created;
    }

    private async Task<HttpResponseMessage> PostAsync(string path, object body) => await _owner.PostAsJsonAsync(path, WithFood(body), Ct);

    private async Task<HttpResponseMessage> OrderCategoriesAsync(params Guid[] categoryIds) =>
        await OrderAsync($"{MenuPath}/category-order", CategoryOrderEtag(await MenuAsync()), new { categoryIds });

    private async Task<HttpResponseMessage> OrderItemsAsync(Guid categoryId, params Guid[] itemIds) =>
        await OrderAsync($"{Categories}/{categoryId}/item-order", ItemOrderEtag(await MenuAsync(), categoryId), new { itemIds });

    private async Task<HttpResponseMessage> OrderAsync(string path, string? etag, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(body) };
        if (etag is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", etag);
        }

        return await _owner.SendAsync(request, Ct);
    }

    private static string CategoryOrderEtag(JsonElement menu) => menu.GetProperty("categoryOrderEtag").GetString()!;

    private static string ItemOrderEtag(JsonElement menu, Guid categoryId) =>
        menu.GetProperty("categories").EnumerateArray().Single(category => Id(category) == categoryId).GetProperty("itemOrderEtag").GetString()!;

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, JsonElement row, string? etag, object? body = null, HttpClient? browser = null)
    {
        using var request = new HttpRequestMessage(method, $"{path}/{Id(row)}");
        if (body is not null)
        {
            request.Content = JsonContent.Create(WithFood(body));
        }

        if (etag is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", etag);
        }

        return await (browser ?? _owner).SendAsync(request, Ct);
    }

    /// <summary>Items are prepared food unless a test says otherwise.</summary>
    private object WithFood(object body) => body is ItemBody item && item.TaxCategoryId == Guid.Empty ? item with { TaxCategoryId = _food } : body;

    /// <summary>What the tenant's audit log says its staff did to the menu, each action once.</summary>
    private async Task<List<string>> ActionsAsync() => await InTenantAsync(async db =>
        (await db.AuditLog.Where(entry => entry.ActorType == ActorType.StaffMember).Select(entry => entry.Action).Distinct().ToListAsync(Ct))
            .Where(action => action.StartsWith("menu", StringComparison.Ordinal)
                || action.StartsWith("category", StringComparison.Ordinal)
                || action.StartsWith("modifier", StringComparison.Ordinal))
            .ToList());

    private async Task<HttpClient> MemberAsync(bool allStores, params string[] permissions)
    {
        var email = SignInRows.NewEmail("member");
        var membership = await SignInRows.AddMemberWithRoleAsync(sql, _tenant, await SignInRows.AddAccountAsync(sql, email, _password), null, permissions);
        if (!allStores)
        {
            await InviteRows.LimitToFirstStoreAsync(sql, _tenant, membership);
        }

        return await SignedInAsync(email);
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

    private sealed record ItemBody(
        string Name, string? Description, object? BasePrice, Guid TaxCategoryId, string[] DietaryTags, Guid[] CategoryIds, object[] ModifierGroups)
    {
        public string? Kind { get; init; }

        public Guid? MealUpgradeComboId { get; init; }
    }

    private sealed record GroupBody(string Name, string? KitchenName, int MinSelections, int? MaxSelections, int FreeSelections, OptionBody[] Options);

    private sealed record OptionBody(Guid? Id, string Name, object PriceDelta, Guid? TaxCategoryId, bool IsDefault)
    {
        public Guid? LinkedMenuItemId { get; init; }
    }
}
