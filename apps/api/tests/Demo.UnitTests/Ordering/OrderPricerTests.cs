using CsCheck;
using Demo.Features.Menus;
using Demo.Features.Ordering;
using Demo.Features.Taxes;
using Demo.Platform.Menus;
using Demo.Platform.Monetary;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Demo.Platform.Taxes;

namespace Demo.UnitTests.Ordering;

public sealed class OrderPricerTests
{
    private static readonly DateOnly _today = new(2026, 12, 23);
    private static readonly Guid _food = Guid.NewGuid();
    private static readonly Guid _softDrink = Guid.NewGuid();
    private static readonly Guid _untaxed = Guid.NewGuid();
    private readonly List<ResolvedItem> _items = [];
    private readonly StoreOrderingSettings _ordering = new() { WebDelivery = true, WebTable = true };
    private readonly StorePaymentSettings _payments = new() { TipsEnabled = true, DeliveryFeeMinor = 499 };
    private TaxPreset _preset = TaxPresets.Austin;
    private StoreSurcharge? _surcharge;
    private IReadOnlyList<TaxComponent>? _taxes;
    private bool _isOpen = true;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Lines_choices_delivery_tip_and_tax_add_up()
    {
        var side = Group("Side", 1, 2, 0, Option("Fries", 0m), Option("Onion rings", 1.50m));
        var burger = Item("Burger", 14.50m, _food, side);
        var cola = Item("Cola", 3m, _softDrink);

        var order = await PriceAsync(OrderType.Delivery, new CartTip(15, null), Line(burger, 2, side.Options[1]), Line(cola, 1));

        order.Lines.Select(line => (line.Name, line.Quantity, line.UnitPrice.Amount, line.Total.Amount)).ShouldBe([("Burger", 2, 16m, 32m), ("Cola", 1, 3m, 3m)]);
        order.Lines[0].Options.Select(option => (option.Name, option.Price.Amount)).ShouldBe([("Onion rings", 1.50m)]);
        order.Subtotal.Amount.ShouldBe(35m);
        order.DeliveryFee.ShouldBe(Usd(4.99m));
        order.Tip.Amount.ShouldBe(5.25m);
        order.Taxes.ShouldHaveSingleItem().Tax.Amount.ShouldBe(3.30m);
        order.Total.Amount.ShouldBe(48.54m);
        order.CanBePlaced.ShouldBeTrue();
    }

    [Fact]
    public async Task Tax_inside_the_price_isnt_added_again()
    {
        _preset = TaxPresets.Sydney;

        var order = await PriceAsync(OrderType.Delivery, null, Line(Item("Pie", 11m, _food), 1));

        order.PricesIncludeTax.ShouldBeTrue();
        order.Total.Amount.ShouldBe(15.99m);
        order.Tax.Amount.ShouldBe(1.45m);
    }

    [Fact]
    public async Task A_surcharge_is_a_percent_of_the_items_and_is_taxed()
    {
        _surcharge = new("Sunday surcharge", 10);

        var order = await PriceAsync(OrderType.Delivery, new CartTip(20, null), Line(Item("Pie", 10.05m, _food), 1));

        order.Surcharge.ShouldNotBeNull().Name.ShouldBe("Sunday surcharge (10%)");
        // Half a cent rounds away from zero, and neither the tip nor the delivery fee counts it.
        (order.Surcharge.Amount.Amount, order.Tip.Amount, order.DeliveryFee!.Amount).ShouldBe((1.01m, 2.01m, 4.99m));
        order.Taxes.ShouldHaveSingleItem().Taxable.Amount.ShouldBe(16.05m);
        (order.Tax.Amount, order.Total.Amount).ShouldBe((1.32m, 19.38m));
        order.Surcharge.Taxes.ShouldHaveSingleItem().Taxable.Amount.ShouldBe(1.01m);
        order.DeliveryFeeTaxes.ShouldHaveSingleItem().Taxable.Amount.ShouldBe(4.99m);
    }

    [Fact]
    public async Task A_surcharge_the_store_doesnt_tax_stays_out_of_the_tax()
    {
        _surcharge = new("Sunday surcharge", 10);
        _taxes = TaxPresets.Austin.ComponentsFor(Guid.NewGuid());
        _taxes[0].AppliesTo = [TaxCategoryKind.PreparedFood];

        var order = await PriceAsync(OrderType.Pickup, null, Line(Item("Pie", 10m, _food), 1));

        order.Taxes.ShouldHaveSingleItem().Taxable.Amount.ShouldBe(10m);
        (order.Surcharge!.Amount.Amount, order.Total.Amount).ShouldBe((1m, 11.83m));
    }

    [Fact]
    public async Task A_surcharge_of_nothing_isnt_shown()
    {
        _surcharge = new("Sunday surcharge", 10);

        (await PriceAsync(OrderType.Pickup, null, Line(Item("Soup", 6m, _food, isSoldOut: true), 1))).Surcharge.ShouldBeNull();
    }

    [Fact]
    public async Task Each_part_of_a_line_is_taxed_by_its_own_category()
    {
        _preset = TaxPresets.Chicago;
        var drink = Group("Drink", 1, 1, 0, Option("Canned cola", 10m, _softDrink), Option("Water", 5m));
        var meal = Item("Meal", 20m, _untaxed, drink);

        var order = await PriceAsync(OrderType.Pickup, null, Line(meal, 1, drink.Options[0]));

        order.Taxes.Select(tax => (tax.Code, tax.Taxable.Amount, tax.Tax.Amount)).ShouldBe(
            [("IL_SALES", 10m, 1.05m), ("CHI_RESTAURANT", 10m, 0.05m), ("MPEA_FOOD", 10m, 0.10m), ("CHI_SOFT_DRINK", 10m, 0.30m)]);
    }

    [Fact]
    public async Task The_dearest_choices_of_a_group_are_the_free_ones()
    {
        var toppings = Group("Toppings", 0, null, 2, Option("Onion", 1m), Option("Ham", 3m), Option("Olives", 2m));
        var pizza = Item("Pizza", 10m, _food, toppings);

        var order = await PriceAsync(OrderType.Pickup, null, Line(pizza, 1, [.. toppings.Options]));

        order.Lines[0].Options.Select(option => (option.Name, option.Price.Amount)).ShouldBe([("Onion", 1m), ("Ham", 0m), ("Olives", 0m)]);
        order.Subtotal.Amount.ShouldBe(11m);
    }

    [Fact]
    public async Task A_line_that_cant_be_ordered_is_named_and_not_charged()
    {
        var side = Group("Side", 1, 1, 0, Option("Fries", 0m), Option("Onion rings", 1.50m), Option("Salad", 0m) with { IsSoldOut = true });
        var burger = Item("Burger", 14.50m, _food, side);
        var soup = Item("Soup", 6m, _food, isSoldOut: true);
        var cola = Item("Cola", 3m, _softDrink);

        var order = await PriceAsync(OrderType.Pickup, null,
            Line(cola, 1),
            new CartLine(Guid.NewGuid(), 1, []),
            Line(soup, 1),
            Line(burger, 1),
            Line(burger, 1, side.Options[0], side.Options[1]),
            Line(burger, 1, side.Options[2]),
            new CartLine(burger.Item.Id, 1, [Guid.NewGuid()]));

        order.Lines.Select(line => line.Problem).ShouldBe(
        [
            null, LineProblem.NotOnMenu, LineProblem.SoldOut, LineProblem.WrongChoices,
            LineProblem.WrongChoices, LineProblem.ChoiceSoldOut, LineProblem.ChoiceNotOffered,
        ]);
        order.Lines[1].Name.ShouldBeNull();
        order.Lines[2].Name.ShouldBe("Soup");
        order.Lines[5].Options.ShouldHaveSingleItem().IsSoldOut.ShouldBeTrue();
        (order.Subtotal.Amount, order.Tax.Amount, order.Total.Amount).ShouldBe((3m, 0.25m, 3.25m));
        order.CanBePlaced.ShouldBeFalse();
    }

    [Fact]
    public async Task A_closed_store_still_prices_the_cart_and_says_so()
    {
        _isOpen = false;

        var order = await PriceAsync(OrderType.Pickup, null, Line(Item("Pie", 11m, _food), 1));

        order.Problems.ShouldBe([OrderProblem.StoreClosed]);
        order.Subtotal.Amount.ShouldBe(11m);
        order.CanBePlaced.ShouldBeFalse();
    }

    [Theory]
    [InlineData(OrderType.Pickup)]
    [InlineData(OrderType.Delivery)]
    [InlineData(OrderType.DineIn)]
    public async Task An_order_type_that_is_off_is_named(OrderType type)
    {
        (_ordering.WebPickup, _ordering.WebDelivery, _ordering.WebTable) = (false, false, false);

        (await PriceAsync(type, null, Line(Item("Pie", 11m, _food), 1))).Problems.ShouldBe([OrderProblem.OrderTypeOff]);
    }

    [Fact]
    public async Task Tips_follow_the_store()
    {
        var pie = Item("Pie", 11m, _food);

        (await PriceAsync(OrderType.Pickup, new CartTip(null, Usd(7m)), Line(pie, 1))).Tip.Amount.ShouldBe(7m);
        var changed = await PriceAsync(OrderType.Pickup, new CartTip(12, null), Line(pie, 1));
        _payments.TipsEnabled = false;
        var off = await PriceAsync(OrderType.Pickup, new CartTip(null, Usd(7m)), Line(pie, 1));
        var none = await PriceAsync(OrderType.Pickup, new CartTip(null, Usd(0m)), Line(pie, 1));

        (changed.Tip.Amount, off.Tip.Amount, none.Tip.Amount).ShouldBe((0m, 0m, 0m));
        changed.Problems.ShouldBe([OrderProblem.TipNotOffered]);
        off.Problems.ShouldBe([OrderProblem.TipNotOffered]);
        none.Problems.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("USD", 50, 0)]
    [InlineData("USD", 51, 1)]
    [InlineData("AUD", 75, 0)]
    [InlineData("AUD", 76, 1)]
    public async Task A_cart_over_the_cap_is_named(string currency, int pies, int problems)
    {
        _preset = currency == "USD" ? TaxPresets.Austin : TaxPresets.Sydney;

        var order = await PriceAsync(OrderType.Pickup, null, Line(Item("Pie", 10m, _food), pies));

        order.Problems.ShouldBe(Enumerable.Repeat(OrderProblem.CartTooLarge, problems));
    }

    [Fact]
    public void The_parts_always_add_up_to_the_total()
    {
        var price = Gen.Int[0, 5_000].Select(minor => minor / 100m);
        var kind = AnyOf(_food, _softDrink, _untaxed);
        var group = Gen.Select(Gen.Int[0, 3], Gen.Select(price, kind).Array[0, 5]);
        var line = Gen.Select(price, kind, Gen.Int[1, 9], group.Array[0, 3], AnyOf(false, false, false, true));
        var cart = Gen.Select(line.Array[1, 20], AnyOf([.. TaxPresets.All]), AnyOf(Enum.GetValues<OrderType>()), AnyOf(0, 10, 15, 20), Gen.Select(Gen.Int[0, 10_000], Gen.Int[0, 2_500]));

        cart.Sample((lines, preset, type, tip, charges) =>
        {
            var (fee, surcharge) = charges;
            var tests = new OrderPricerTests { _preset = preset, _surcharge = surcharge == 0 ? null : new("Surcharge", surcharge / 100m) };
            tests._payments.DeliveryFeeMinor = fee;
            var cartLines = lines.Select(row =>
            {
                ResolvedGroup[] groups = [.. row.Item4.Select(g => Group("Group", 0, null, g.Item1, [.. g.Item2.Select(o => tests.Option("Option", o.Item1, o.Item2))]))];
                return Line(tests.Item("Item", row.Item1, row.Item2, row.Item5, groups), row.Item3, [.. groups.SelectMany(g => g.Options)]);
            }).ToArray();

            var order = tests.PriceAsync(type, tip == 0 ? null : new CartTip(tip, null), cartLines).GetAwaiter().GetResult();

            order.Lines.Select(row => row.Problem is null).ShouldBe(lines.Select(row => !row.Item5));
            order.Lines.ShouldAllBe(row => row.Total.Minor == row.UnitPrice.Minor * row.Quantity);
            order.Subtotal.Minor.ShouldBe(order.Lines.Where(row => row.Problem is null).Sum(row => row.Total.Minor));
            order.Tax.Minor.ShouldBe(order.Taxes.Sum(tax => tax.Tax.Minor));
            order.Taxes.ShouldAllBe(tax => tax.Tax.Minor == tax.ByLine.Sum(share => share.Tax.Minor));
            (order.DeliveryFee is null).ShouldBe(type != OrderType.Delivery);
            order.Total.Minor.ShouldBe(
                order.Subtotal.Minor + (order.DeliveryFee?.Minor ?? 0) + (order.Surcharge?.Amount.Minor ?? 0) + order.Tip.Minor + (order.PricesIncludeTax ? 0 : order.Tax.Minor));
        }, iter: 500);
    }

    private static Gen<T> AnyOf<T>(params T[] values) => Gen.Int[0, values.Length - 1].Select(index => values[index]);

    private static Money Usd(decimal amount) => new(amount, "USD");

    private Money Of(decimal amount) => new(amount, _preset.Currency);

    private ResolvedOption Option(string name, decimal price, Guid? taxCategory = null) =>
        new(new ModifierOption { Id = Guid.NewGuid(), Name = name, TaxCategoryId = taxCategory }, Of(price), false);

    private static ResolvedGroup Group(string name, int min, int? max, int free, params ResolvedOption[] options) =>
        new(new ModifierGroup { Id = Guid.NewGuid(), Name = name, FreeSelections = free }, min, max, options);

    private ResolvedItem Item(string name, decimal price, Guid taxCategory, params ResolvedGroup[] groups) => Item(name, price, taxCategory, false, groups);

    private ResolvedItem Item(string name, decimal price, Guid taxCategory, bool isSoldOut, params ResolvedGroup[] groups)
    {
        var item = new ResolvedItem(
            new MenuItem { Id = Guid.NewGuid(), Name = name, BasePrice = price, TaxCategoryId = taxCategory }, Of(price), null, isSoldOut, groups);
        _items.Add(item);
        return item;
    }

    private static CartLine Line(ResolvedItem item, int quantity, params ResolvedOption[] options) =>
        new(item.Item.Id, quantity, [.. options.Select(option => option.Option.Id)]);

    private Task<PricedOrder> PriceAsync(OrderType type, CartTip? tip, params CartLine[] lines) =>
        new OrderPricer(new TaxCalculator()).PriceAsync(
            new StoreTerms(
                new ResolvedMenu(_isOpen, null, [new ResolvedCategory(new Category { Name = "All" }, _items)]),
                _ordering,
                _payments,
                _surcharge,
                new Dictionary<Guid, TaxCategoryKind> { [_food] = TaxCategoryKind.PreparedFood, [_softDrink] = TaxCategoryKind.SoftDrink, [_untaxed] = TaxCategoryKind.NonTaxable },
                TaxComponent.InForce(_taxes ?? _preset.ComponentsFor(Guid.NewGuid()), _today),
                TaxProfile: null,
                _preset.Market == Platform.Tenancy.Market.AU,
                _preset.Currency),
            new Cart(OrderSource.Web, type, lines, tip),
            Ct);
}
