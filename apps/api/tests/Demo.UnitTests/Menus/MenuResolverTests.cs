using Demo.Features.Menus;
using Demo.Platform.Menus;
using Demo.Platform.Tenancy;

namespace Demo.UnitTests.Menus;

/// <summary>What a store sells at a moment (D9.3): the shared menu, the store's changes, sold out and hours.</summary>
public sealed class MenuResolverTests
{
    // Wednesday 23 December 2026, noon in Chicago.
    private static readonly DateTime _noon = new(2026, 12, 23, 18, 0, 0, DateTimeKind.Utc);

    private readonly Store _store = new() { Id = Guid.NewGuid(), Slug = "chicago", Name = "Chicago", TimeZone = "America/Chicago", TaxMarket = Market.US };
    private readonly List<Category> _categories = [];
    private readonly List<CategoryItem> _categoryItems = [];
    private readonly List<MenuItem> _items = [];
    private readonly List<MenuItemModifierGroup> _links = [];
    private readonly List<ModifierGroup> _groups = [];
    private readonly List<ModifierOption> _options = [];
    private readonly List<StoreMenuItem> _storeItems = [];
    private readonly List<StoreModifierOption> _storeOptions = [];
    private readonly List<StoreSoldOut> _soldOut = [];
    private readonly List<StoreOpeningPeriod> _hours = [];

    [Fact]
    public void A_store_that_changed_nothing_sells_the_shared_menu_in_order()
    {
        var mains = AddCategory("Mains", 2);
        var starters = AddCategory("Starters", 1);
        AddItem("Pasta", 12m, mains, 2);
        AddItem("Burger", 14.50m, mains, 1);
        AddItem("Soup", 6m, starters, 1);

        var menu = Resolve();

        menu.Categories.Select(row => row.Category.Name).ShouldBe(["Starters", "Mains"]);
        menu.Categories[1].Items.Select(item => (item.Item.Name, item.Price.Amount, item.Price.Currency, item.IsSoldOut))
            .ShouldBe([("Burger", 14.50m, "USD", false), ("Pasta", 12m, "USD", false)]);
    }

    [Fact]
    public void The_stores_own_price_and_place_win()
    {
        var mains = AddCategory("Mains");
        AddItem("Burger", 14.50m, mains, 1);
        var pasta = AddItem("Pasta", 12m, mains, 2);
        _storeItems.Add(new StoreMenuItem { MenuItemId = pasta.Id, Price = 0m, SortOrder = 0 });

        Resolve().Categories[0].Items.Select(item => (item.Item.Name, item.Price.Amount)).ShouldBe([("Pasta", 0m), ("Burger", 14.50m)]);
    }

    [Fact]
    public void Hidden_items_uncategorised_items_and_empty_categories_are_left_out()
    {
        var mains = AddCategory("Mains");
        AddItem("Burger", 14.50m, mains);
        var soup = AddItem("Soup", 6m, AddCategory("Starters"));
        _items.Add(new MenuItem { Id = Guid.NewGuid(), Name = "Nowhere", BasePrice = 1m, TaxCategoryId = Guid.NewGuid() });
        _storeItems.Add(new StoreMenuItem { MenuItemId = soup.Id, IsHidden = true });

        var menu = Resolve();

        menu.Categories.ShouldHaveSingleItem().Items.ShouldHaveSingleItem().Item.Name.ShouldBe("Burger");
    }

    [Fact]
    public void An_item_is_sold_out_until_its_time()
    {
        var burger = AddItem("Burger", 14.50m, AddCategory("Mains"));
        _soldOut.Add(new StoreSoldOut { MenuItemId = burger.Id, UntilUtc = _noon.AddHours(1) });

        Only(Resolve()).IsSoldOut.ShouldBeTrue();
        Only(Resolve(_noon.AddHours(1))).IsSoldOut.ShouldBeFalse();
    }

    [Fact]
    public void Options_have_the_stores_price_without_the_ones_it_hides()
    {
        var side = AddGroup(AddItem("Burger", 14.50m, AddCategory("Mains")), min: 0);
        AddOption(side, "Fries", 0m, 1);
        var rings = AddOption(side, "Onion rings", 2m, 2);
        var salad = AddOption(side, "Salad", 1m, 3);
        _storeOptions.Add(new StoreModifierOption { ModifierOptionId = rings.Id, PriceDelta = 2.50m });
        _storeOptions.Add(new StoreModifierOption { ModifierOptionId = salad.Id, IsHidden = true });
        _soldOut.Add(new StoreSoldOut { ModifierOptionId = rings.Id });

        var item = Only(Resolve());

        item.Groups.ShouldHaveSingleItem().Options.Select(option => (option.Option.Name, option.PriceDelta.Amount, option.IsSoldOut))
            .ShouldBe([("Fries", 0m, false), ("Onion rings", 2.50m, true)]);
        item.IsSoldOut.ShouldBeFalse();
    }

    [Theory]
    [InlineData(2, null, 0, 0, false)]
    [InlineData(2, null, 1, 0, true)]
    [InlineData(2, null, 0, 1, true)]
    [InlineData(1, null, 1, 0, false)]
    [InlineData(1, null, 1, 1, true)]
    [InlineData(1, null, 0, 2, true)]
    [InlineData(2, 0, 1, 1, false)]
    [InlineData(0, 2, 1, 0, true)]
    public void An_item_cant_be_ordered_once_a_required_group_has_too_few_options(int groupMin, int? itemMin, int soldOut, int hidden, bool itemSoldOut)
    {
        var side = AddGroup(AddItem("Burger", 14.50m, AddCategory("Mains")), groupMin, itemMin);
        ModifierOption[] options = [AddOption(side, "Fries", 0m, 1), AddOption(side, "Salad", 1m, 2)];
        _soldOut.AddRange(options.Take(soldOut).Select(option => new StoreSoldOut { ModifierOptionId = option.Id }));
        _storeOptions.AddRange(options.Skip(soldOut).Take(hidden).Select(option => new StoreModifierOption { ModifierOptionId = option.Id, IsHidden = true }));

        Only(Resolve()).IsSoldOut.ShouldBe(itemSoldOut);
        Only(Resolve()).Lacking.ShouldBe(itemSoldOut ? [side] : []);
    }

    [Fact]
    public void A_group_with_nothing_left_to_choose_is_left_out()
    {
        var side = AddGroup(AddItem("Burger", 14.50m, AddCategory("Mains")), min: 0);
        _storeOptions.Add(new StoreModifierOption { ModifierOptionId = AddOption(side, "Fries", 0m, 1).Id, IsHidden = true });

        var item = Only(Resolve());

        item.Groups.ShouldBeEmpty();
        item.IsSoldOut.ShouldBeFalse();
    }

    [Fact]
    public void An_items_own_limits_win_over_the_groups()
    {
        var burger = AddItem("Burger", 14.50m, AddCategory("Mains"));
        var side = AddGroup(burger, min: 0, itemMin: 1, max: 3, itemMax: 2);
        AddOption(side, "Fries", 0m, 1);

        var group = Only(Resolve()).Groups.ShouldHaveSingleItem();

        (group.MinSelections, group.MaxSelections).ShouldBe((1, 2));
    }

    [Fact]
    public void An_archived_group_that_is_still_linked_is_left_out()
    {
        AddGroup(AddItem("Burger", 14.50m, AddCategory("Mains")), min: 1);
        _groups.Clear();

        var item = Only(Resolve());

        item.Groups.ShouldBeEmpty();
        item.IsSoldOut.ShouldBeFalse();
    }

    [Fact]
    public void A_combos_option_has_the_item_it_stands_for_with_the_items_own_choices_at_the_stores_prices()
    {
        var mains = AddCategory("Mains");
        var (combo, burger) = (AddCombo("Burger meal", mains), AddItem("Burger", 14.50m, mains, 1));
        AddOption(AddGroup(burger, min: 0), "No pickles", 0m, 1);
        var part = AddOption(AddGroup(combo, min: 1), "Burger", 0m, 1);
        part.LinkedMenuItemId = burger.Id;
        _storeItems.Add(new StoreMenuItem { MenuItemId = burger.Id, Price = 16m });

        var option = Resolved(combo).Groups.ShouldHaveSingleItem().Options.ShouldHaveSingleItem();

        option.Part.ShouldNotBeNull().Item.ShouldBe(burger);
        option.Part.Price.Amount.ShouldBe(16m);
        option.Part.Groups.ShouldHaveSingleItem().Options.ShouldHaveSingleItem().Option.Name.ShouldBe("No pickles");
        Resolved(burger).Groups.ShouldHaveSingleItem().Options.ShouldHaveSingleItem().Part.ShouldBeNull();
    }

    [Fact]
    public void A_part_need_not_be_on_the_menu_by_itself()
    {
        var combo = AddCombo("Burger meal", AddCategory("Mains"));
        var sauce = new MenuItem { Id = Guid.NewGuid(), Name = "Meal sauce", BasePrice = 1m, TaxCategoryId = Guid.NewGuid() };
        _items.Add(sauce);
        AddOption(AddGroup(combo, min: 1), "Sauce", 0m, 1).LinkedMenuItemId = sauce.Id;

        Resolved(combo).Groups.ShouldHaveSingleItem().Options.ShouldHaveSingleItem().Part.ShouldNotBeNull().Item.ShouldBe(sauce);
    }

    [Fact]
    public void A_part_is_sold_out_with_its_item_and_the_combo_once_a_required_group_has_too_few()
    {
        var mains = AddCategory("Mains");
        var combo = AddCombo("Burger meal", mains);
        var drink = AddGroup(combo, min: 1);
        MenuItem[] drinks = [AddItem("Cola", 3m, mains, 1), AddItem("Tea", 3m, mains, 2)];
        AddOption(drink, "Cola", 0m, 1).LinkedMenuItemId = drinks[0].Id;
        AddOption(drink, "Tea", 0m, 2).LinkedMenuItemId = drinks[1].Id;

        _soldOut.Add(new StoreSoldOut { MenuItemId = drinks[0].Id });
        var one = Resolved(combo);
        _soldOut.Add(new StoreSoldOut { MenuItemId = drinks[1].Id });
        var none = Resolved(combo);

        one.Groups.ShouldHaveSingleItem().Options.Select(option => option.IsSoldOut).ShouldBe([true, false]);
        one.IsSoldOut.ShouldBeFalse();
        none.IsSoldOut.ShouldBeTrue();
    }

    [Fact]
    public void A_part_is_sold_out_when_its_item_lacks_a_choice_it_requires()
    {
        var mains = AddCategory("Mains");
        var (combo, soda) = (AddCombo("Burger meal", mains), AddItem("Soda", 3m, mains, 1));
        var size = AddOption(AddGroup(soda, min: 1), "Regular", 0m, 1);
        AddOption(AddGroup(combo, min: 1), "Soda", 0m, 1).LinkedMenuItemId = soda.Id;
        _soldOut.Add(new StoreSoldOut { ModifierOptionId = size.Id });

        Resolved(combo).IsSoldOut.ShouldBeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_part_whose_item_the_store_hides_or_that_was_archived_isnt_offered(bool hidden)
    {
        var mains = AddCategory("Mains");
        var combo = AddCombo("Burger meal", mains);
        var drink = AddGroup(combo, min: 1);
        MenuItem[] drinks = [AddItem("Cola", 3m, mains, 1), AddItem("Tea", 3m, mains, 2)];
        AddOption(drink, "Cola", 0m, 1).LinkedMenuItemId = drinks[0].Id;
        AddOption(drink, "Tea", 0m, 2).LinkedMenuItemId = drinks[1].Id;
        if (hidden)
        {
            _storeItems.Add(new StoreMenuItem { MenuItemId = drinks[0].Id, IsHidden = true });
        }
        else
        {
            _items.Remove(drinks[0]);
        }

        Resolved(combo).Groups.ShouldHaveSingleItem().Options.ShouldHaveSingleItem().Option.Name.ShouldBe("Tea");
    }

    [Fact]
    public void A_store_can_hide_or_sell_out_a_combos_option_and_keep_its_item()
    {
        var mains = AddCategory("Mains");
        var (combo, cola) = (AddCombo("Burger meal", mains), AddItem("Cola", 3m, mains, 1));
        var drink = AddGroup(combo, min: 0);
        var (hidden, soldOut) = (AddOption(drink, "Cola", 0m, 1), AddOption(drink, "Large cola", 1m, 2));
        (hidden.LinkedMenuItemId, soldOut.LinkedMenuItemId) = (cola.Id, cola.Id);
        _storeOptions.Add(new StoreModifierOption { ModifierOptionId = hidden.Id, IsHidden = true });
        _soldOut.Add(new StoreSoldOut { ModifierOptionId = soldOut.Id });

        var option = Resolved(combo).Groups.ShouldHaveSingleItem().Options.ShouldHaveSingleItem();

        (option.Option.Name, option.IsSoldOut, option.Part!.IsSoldOut).ShouldBe(("Large cola", true, false));
        Resolved(cola).IsSoldOut.ShouldBeFalse();
    }

    [Fact]
    public void A_link_to_another_combo_isnt_offered()
    {
        var mains = AddCategory("Mains");
        var (combo, other) = (AddCombo("Burger meal", mains), AddCombo("Family meal", mains, 1));
        // Each links to the other, so whichever is resolved last finds the first.
        AddOption(AddGroup(combo, min: 1), "Family meal", 0m, 1).LinkedMenuItemId = other.Id;
        AddOption(AddGroup(other, min: 1), "Burger meal", 0m, 1).LinkedMenuItemId = combo.Id;

        ResolvedItem[] both = [Resolved(combo), Resolved(other)];

        both.ShouldAllBe(meal => meal.Groups.Count == 0 && meal.IsSoldOut);
    }

    [Theory]
    [InlineData("nothing", true)]
    [InlineData("the combo is hidden", false)]
    [InlineData("the combo is sold out", false)]
    [InlineData("the combo is archived", false)]
    [InlineData("the combo is in no category", false)]
    [InlineData("the item is sold out", false)]
    [InlineData("the item is sold out in it", false)]
    [InlineData("the item is hidden in it", false)]
    [InlineData("the item was taken out of it", false)]
    public void An_item_offers_its_meal_while_the_store_can_sell_it_with_the_item(string change, bool offered)
    {
        var mains = AddCategory("Mains");
        var (combo, burger) = (AddCombo("Burger meal", mains), AddItem("Burger", 14.50m, mains, 1));
        burger.MealUpgradeComboId = combo.Id;
        var main = AddGroup(combo, min: 1);
        AddOption(main, "Salad", 0m, 2);
        var option = AddOption(main, "Burger", 0m, 1);
        option.LinkedMenuItemId = burger.Id;
        _ = change switch
        {
            "the combo is hidden" => Add(_storeItems, new() { MenuItemId = combo.Id, IsHidden = true }),
            "the combo is sold out" => Add(_soldOut, new() { MenuItemId = combo.Id }),
            "the combo is archived" => _items.Remove(combo),
            "the combo is in no category" => _categoryItems.RemoveAll(link => link.MenuItemId == combo.Id) == 1,
            "the item is sold out" => Add(_soldOut, new() { MenuItemId = burger.Id }),
            "the item is sold out in it" => Add(_soldOut, new() { ModifierOptionId = option.Id }),
            "the item is hidden in it" => Add(_storeOptions, new() { ModifierOptionId = option.Id, IsHidden = true }),
            "the item was taken out of it" => _options.Remove(option),
            _ => true,
        };

        Resolved(burger).MealId.ShouldBe(offered ? combo.Id : null);

        static bool Add<T>(List<T> rows, T row)
        {
            rows.Add(row);
            return true;
        }
    }

    [Fact]
    public void A_closed_store_says_when_it_opens()
    {
        _hours.Add(new StoreOpeningPeriod { Day = DayOfWeek.Wednesday, OpensAt = new(11, 0), ClosesAt = new(14, 0) });
        _hours.Add(new StoreOpeningPeriod { Day = DayOfWeek.Wednesday, OpensAt = new(17, 0), ClosesAt = new(22, 0) });

        var open = Resolve();
        var closed = Resolve(_noon.AddHours(3));

        (open.IsOpen, open.OpensAtUtc).ShouldBe((true, null));
        (closed.IsOpen, closed.OpensAtUtc).ShouldBe((false, _noon.AddHours(5)));
    }

    private ResolvedMenu Resolve(DateTime? utc = null) => MenuResolver.Resolve(
        new MenuRows(_store, "USD", _categories, _categoryItems, _items, [], _links, _groups, _options, _storeItems, _storeOptions, _soldOut, _hours), utc ?? _noon);

    private static ResolvedItem Only(ResolvedMenu menu) => menu.Categories.ShouldHaveSingleItem().Items.ShouldHaveSingleItem();

    private ResolvedItem Resolved(MenuItem item) => Resolve().Categories.SelectMany(category => category.Items).Single(row => row.Item == item);

    private Category AddCategory(string name, int place = 0)
    {
        var category = new Category { Id = Guid.NewGuid(), Name = name, SortOrder = place };
        _categories.Add(category);
        return category;
    }

    private MenuItem AddCombo(string name, Category category, int place = 0) => AddItem(name, 18m, category, place, MenuItemKind.Combo);

    private MenuItem AddItem(string name, decimal price, Category category, int place = 0, MenuItemKind kind = MenuItemKind.Standard)
    {
        var item = new MenuItem { Id = Guid.NewGuid(), Kind = kind, Name = name, BasePrice = price, TaxCategoryId = Guid.NewGuid() };
        _items.Add(item);
        _categoryItems.Add(new CategoryItem { CategoryId = category.Id, MenuItemId = item.Id, SortOrder = place });
        return item;
    }

    private ModifierGroup AddGroup(MenuItem item, int min, int? itemMin = null, int? max = null, int? itemMax = null)
    {
        var group = new ModifierGroup { Id = Guid.NewGuid(), Name = "Choose a side", MinSelections = min, MaxSelections = max };
        _groups.Add(group);
        _links.Add(new MenuItemModifierGroup { MenuItemId = item.Id, ModifierGroupId = group.Id, MinSelections = itemMin, MaxSelections = itemMax });
        return group;
    }

    private ModifierOption AddOption(ModifierGroup group, string name, decimal delta, int place)
    {
        var option = new ModifierOption { Id = Guid.NewGuid(), ModifierGroupId = group.Id, Name = name, PriceDelta = delta, SortOrder = place };
        _options.Add(option);
        return option;
    }
}
