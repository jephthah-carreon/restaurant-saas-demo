using Demo.Features.Menus;
using Demo.Features.Ordering;
using Demo.Features.Taxes;
using Demo.Platform.Menus;
using Demo.Platform.Monetary;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Demo.Platform.Taxes;
using Demo.Platform.Tenancy;

namespace Demo.UnitTests.Ordering;

/// <summary>An order keeps what was sold as it was sold, whatever happens to the menu later (D9.1 (5)).</summary>
public sealed class OrderSnapshotTests
{
    private static readonly DateTime _placedAt = new(2026, 12, 24, 7, 30, 0, DateTimeKind.Utc);
    private static readonly Guid _food = Guid.NewGuid();
    private static readonly Guid _softDrink = Guid.NewGuid();
    private readonly Store _store = new()
    {
        Id = Guid.NewGuid(),
        Slug = "chicago",
        Name = "Chicago",
        TimeZone = "America/Chicago",
        TaxMarket = Market.US,
    };

    private readonly MenuItem _meal = new() { Id = Guid.NewGuid(), Name = "Meal", BasePrice = 20m, TaxCategoryId = _food };
    private readonly ModifierOption _cola = new() { Id = Guid.NewGuid(), Name = "Canned cola", TaxCategoryId = _softDrink };
    private StoreSurcharge? _surcharge;
    private EnteredPromo? _promo;
    private int _freeChoices;
    private long _deliveryFee = 499;
    private readonly Category _mains = new() { Id = Guid.NewGuid(), MenuId = Guid.NewGuid(), Name = "Mains" };

    [Fact]
    public async Task An_order_copies_names_prices_choices_and_tax_rates()
    {
        var order = await OrderAsync(OrderType.Delivery, TaxPresets.Chicago);
        _meal.Name = "Renamed";
        _meal.BasePrice = 99m;
        _cola.Name = "Renamed";

        order.MenuId.ShouldBe(_mains.MenuId);
        order.Lines.Select(line => (line.Kind, line.MenuItemId, line.Name, line.Quantity, line.UnitPriceMinor, line.TotalMinor, line.SortOrder)).ShouldBe([
            (OrderLineKind.Item, _meal.Id, "Meal", 2, 2200, 4400, 0),
            (OrderLineKind.DeliveryFee, null, "Delivery fee", 1, 499, 499, 1),
        ]);
        order.Lines[0].Options.Select(option => (option.ModifierOptionId, option.Name, option.PriceMinor, option.SortOrder)).ShouldBe([(_cola.Id, "Canned cola", 200, 0)]);
        order.Taxes.Select(tax => (tax.Code, tax.Rate)).ShouldContain(("CHI_SOFT_DRINK", 0.03m));
        order.Taxes.Single(tax => tax.Code == "CHI_SOFT_DRINK").TaxableMinor.ShouldBe(400);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_amounts_add_up_to_the_total_the_customer_saw(bool pricesIncludeTax)
    {
        var order = await OrderAsync(OrderType.Delivery, pricesIncludeTax ? TaxPresets.Sydney : TaxPresets.Chicago, pricesIncludeTax);

        (order.SubtotalMinor, order.ChargesMinor, order.DiscountMinor, order.TipMinor).ShouldBe((4400, 499, 0, 440));
        order.TotalMinor.ShouldBe(4400 + 499 + 440 + (pricesIncludeTax ? 0 : order.TaxMinor));
        order.TaxMinor.ShouldBe(order.Taxes.Sum(tax => tax.TaxMinor));
        order.TaxMinor.ShouldBeGreaterThan(0);
        foreach (var tax in order.Taxes)
        {
            var shares = order.Lines.SelectMany(line => line.Taxes).Where(share => share.OrderTax == tax).ToList();
            shares.Sum(share => share.TaxMinor).ShouldBe(tax.TaxMinor);
            shares.Sum(share => share.TaxableMinor).ShouldBe(tax.TaxableMinor);
        }
    }

    [Fact]
    public async Task A_surcharge_is_a_line_of_its_own_and_part_of_the_tax()
    {
        _surcharge = new("Holiday surcharge", 12.5m);

        var order = await OrderAsync(OrderType.Delivery, TaxPresets.Sydney, pricesIncludeTax: true);

        order.Lines.Select(line => (line.Kind, line.Name, line.Quantity, line.UnitPriceMinor, line.TotalMinor, line.SortOrder)).ShouldBe([
            (OrderLineKind.Item, "Meal", 2, 2200, 4400, 0),
            (OrderLineKind.DeliveryFee, "Delivery fee", 1, 499, 499, 1),
            (OrderLineKind.Surcharge, "Holiday surcharge (12.5%)", 1, 550, 550, 2),
        ]);
        (order.SubtotalMinor, order.ChargesMinor, order.TipMinor, order.TotalMinor).ShouldBe((4400, 1049, 440, 5889));
        order.Lines.Select(line => line.SurchargePercent).ShouldBe([null, null, 12.5m]);
        order.Lines[2].Taxes.ShouldHaveSingleItem().TaxableMinor.ShouldBe(550);
        order.Lines.SelectMany(line => line.Taxes).Sum(share => share.TaxMinor).ShouldBe(order.TaxMinor);
    }

    [Fact]
    public async Task A_promo_code_is_kept_with_each_lines_share()
    {
        var code = new PromoCode { Id = Guid.NewGuid(), Code = "SPRING", Percent = 25, Currency = "USD" };
        _promo = new("spring", code, null);

        var order = await OrderAsync(OrderType.Delivery, TaxPresets.Chicago);

        var discount = order.Discounts.ShouldHaveSingleItem();
        (discount.Kind, discount.Code, discount.PromoCodeId, discount.AmountMinor, discount.CreatedAtUtc)
            .ShouldBe((OrderDiscountKind.PromoCode, "SPRING", code.Id, 1100, _placedAt));
        (order.SubtotalMinor, order.DiscountMinor, order.TipMinor).ShouldBe((4400, 1100, 330));
        order.TotalMinor.ShouldBe(4400 - 1100 + 499 + 330 + order.TaxMinor);
        order.Lines.Select(line => (line.Kind, line.TotalMinor, line.DiscountMinor)).ShouldBe([(OrderLineKind.Item, 4400, 1100), (OrderLineKind.DeliveryFee, 499, 0)]);
    }

    [Fact]
    public async Task A_line_a_code_makes_free_still_says_which_taxes_apply_to_it()
    {
        _promo = new("free", new PromoCode { Id = Guid.NewGuid(), Code = "FREE", AmountMinor = 4400, Currency = "AUD" }, null);

        var order = await OrderAsync(OrderType.Delivery, TaxPresets.Sydney, pricesIncludeTax: true);

        (order.Lines[0].TotalMinor, order.Lines[0].DiscountMinor).ShouldBe((4400, 4400));
        order.Lines[0].Taxes.Select(share => (share.OrderTax, share.TaxableMinor, share.TaxMinor)).ShouldBe([(order.Taxes[0], 0, 0)]);
        order.Lines[0].Taxes[0].UndiscountedMinor.ShouldBe(4400);
        (order.Taxes[0].TaxableMinor, order.TaxMinor).ShouldBe((499, 45));
    }

    [Fact]
    public async Task A_tax_on_nothing_but_a_choice_without_a_price_doesnt_apply_to_the_line()
    {
        _freeChoices = 1;

        var order = await OrderAsync(OrderType.Pickup, TaxPresets.Chicago);

        order.Lines.ShouldHaveSingleItem().Taxes.Select(share => share.OrderTax.Code).ShouldBe(["IL_SALES", "CHI_RESTAURANT", "MPEA_FOOD"], ignoreOrder: true);
    }

    [Fact]
    public async Task A_free_delivery_bears_no_tax()
    {
        _deliveryFee = 0;

        var order = await OrderAsync(OrderType.Delivery, TaxPresets.Sydney, pricesIncludeTax: true);

        var fee = order.Lines.Single(line => line.Kind == OrderLineKind.DeliveryFee);
        fee.TotalMinor.ShouldBe(0);
        fee.Taxes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_line_taxed_in_two_kinds_keeps_both_in_one_share_per_tax()
    {
        var order = await OrderAsync(OrderType.Pickup, TaxPresets.Chicago);

        var line = order.Lines.ShouldHaveSingleItem();
        line.Taxes.Select(share => (share.OrderTax.Code, share.TaxableMinor, share.UndiscountedMinor)).ShouldBe(
            [("IL_SALES", 4400, 4400), ("CHI_RESTAURANT", 4400, 4400), ("MPEA_FOOD", 4400, 4400), ("CHI_SOFT_DRINK", 400, 400)], ignoreOrder: true);
    }

    [Fact]
    public async Task An_order_starts_unpaid_on_its_stores_trading_day()
    {
        var order = await OrderAsync(OrderType.Pickup, TaxPresets.Chicago);

        // 01:30 in Chicago still counts towards the day before, which closes at 04:00.
        (order.BusinessDate, order.LocalHour).ShouldBe((new DateOnly(2026, 12, 23), 1));
        (order.StoreId, order.Number, order.PlacedAtUtc, order.Currency).ShouldBe((_store.Id, 7, _placedAt, "USD"));
        (order.Source, order.Type).ShouldBe((OrderSource.Web, OrderType.Pickup));
        (order.Status, order.PaymentStatus, order.RefundedMinor).ShouldBe((OrderStatus.AwaitingPayment, PaymentStatus.Unpaid, 0));
        var placed = order.History.ShouldHaveSingleItem();
        (placed.From, placed.To, placed.AtUtc).ShouldBe((null, OrderStatus.AwaitingPayment, _placedAt));
    }

    [Fact]
    public async Task A_combo_is_a_line_with_a_line_for_each_part()
    {
        var (burger, can) = (new MenuItem { Id = Guid.NewGuid(), Name = "Burger", BasePrice = 15m, TaxCategoryId = _food }, new MenuItem { Id = Guid.NewGuid(), Name = "Cola", BasePrice = 5m, TaxCategoryId = _softDrink });
        ResolvedGroup Choice(ResolvedOption option) => new(new ModifierGroup { Id = Guid.NewGuid(), Name = "Choice" }, 0, 1, [option]);
        ResolvedOption Option(string name, ResolvedItem? part) =>
            new(new ModifierOption { Id = Guid.NewGuid(), Name = name }, Money.Zero("USD"), IsSoldOut: false) { Part = part };
        ResolvedItem Of(MenuItem item, params ResolvedGroup[] groups) => new(item, new Money(item.BasePrice, "USD"), null, IsSoldOut: false, groups);
        var (pickles, dip) = (Option("No pickles", null), Option("Dip", null));
        var (main, drink) = (Option("Burger", Of(burger, Choice(pickles))), Option("Cola", Of(can)));
        var meal = new MenuItem { Id = Guid.NewGuid(), Kind = MenuItemKind.Combo, Name = "Burger meal", BasePrice = 16m, TaxCategoryId = _food };
        var (terms, cart, _) = await PriceAsync(OrderType.Delivery, TaxPresets.Chicago, pricesIncludeTax: false, isOpen: true);
        terms = terms with { Menu = terms.Menu with { Categories = [new(_mains, [Of(meal, Choice(main), Choice(drink), Choice(dip)), .. terms.Menu.Categories[0].Items])] } };
        cart = cart with
        {
            Lines =
            [
                new(meal.Id, 2, [main.Option.Id, drink.Option.Id, dip.Option.Id]) { PartOptionIds = new Dictionary<Guid, IReadOnlyList<Guid>> { [main.Option.Id] = [pickles.Option.Id] } },
                .. cart.Lines,
            ],
        };
        var priced = await new OrderPricer(new TaxCalculator()).PriceAsync(terms, cart, null, TestContext.Current.CancellationToken);

        var order = OrderSnapshot.Of(_store, terms, cart, priced, 7, _placedAt);

        order.Lines.Select(line => (line.Kind, line.MenuItemId, line.Name, line.Quantity, line.UnitPriceMinor, line.TotalMinor, line.SortOrder)).ShouldBe([
            (OrderLineKind.Combo, meal.Id, "Burger meal", 2, 0, 0, 0),
            (OrderLineKind.ComboPart, burger.Id, "Burger", 2, 1200, 2400, 1),
            (OrderLineKind.ComboPart, can.Id, "Cola", 2, 400, 800, 2),
            (OrderLineKind.Item, _meal.Id, "Meal", 2, 2200, 4400, 3),
            (OrderLineKind.DeliveryFee, null, "Delivery fee", 1, 499, 499, 4),
        ]);
        order.Lines[0].Id.ShouldNotBe(Guid.Empty);
        order.Lines.Select(line => line.ParentLineId).ShouldBe([null, order.Lines[0].Id, order.Lines[0].Id, null, null]);
        order.Lines.Select(line => string.Join(", ", line.Options.Select(option => option.Name))).ShouldBe(["Dip", "No pickles", "", "Canned cola", ""]);
        order.Lines[2].Taxes.Select(share => share.OrderTax!.Code).ShouldContain("CHI_SOFT_DRINK");
        order.Lines[1].Taxes.Select(share => share.OrderTax!.Code).ShouldNotContain("CHI_SOFT_DRINK");
        order.WholeOf(order.Lines[0], line => line.TotalMinor).ShouldBe(3200);
        order.WholeOf(order.Lines[1], line => line.TotalMinor).ShouldBe(2400);
        order.SubtotalMinor.ShouldBe(7600);
    }

    [Fact]
    public async Task A_cart_with_a_problem_never_becomes_an_order()
    {
        var closed = await PriceAsync(OrderType.Pickup, TaxPresets.Chicago, pricesIncludeTax: false, isOpen: false);

        Should.Throw<ArgumentException>(() => OrderSnapshot.Of(_store, closed.Terms, closed.Cart, closed.Priced, 1, _placedAt));
    }

    private async Task<Order> OrderAsync(OrderType type, TaxPreset taxes, bool pricesIncludeTax = false)
    {
        var (terms, cart, priced) = await PriceAsync(type, taxes, pricesIncludeTax, isOpen: true);
        return OrderSnapshot.Of(_store, terms, cart, priced, 7, _placedAt);
    }

    private async Task<(StoreTerms Terms, Cart Cart, PricedOrder Priced)> PriceAsync(OrderType type, TaxPreset taxes, bool pricesIncludeTax, bool isOpen)
    {
        var currency = pricesIncludeTax ? "AUD" : "USD";
        var group = new ResolvedGroup(
            new ModifierGroup { Id = Guid.NewGuid(), Name = "Drink", FreeSelections = _freeChoices }, 0, 1, [new ResolvedOption(_cola, new Money(2m, currency), IsSoldOut: false)]);
        var item = new ResolvedItem(_meal, new Money(_meal.BasePrice, currency), null, IsSoldOut: false, [group]);
        var terms = new StoreTerms(
            new ResolvedMenu(isOpen, null, [new ResolvedCategory(_mains, [item])]),
            new StoreOrderingSettings { WebDelivery = true },
            new StorePaymentSettings { TipsEnabled = true, DeliveryFeeMinor = _deliveryFee },
            _surcharge,
            new Dictionary<Guid, TaxCategoryKind> { [_food] = TaxCategoryKind.PreparedFood, [_softDrink] = TaxCategoryKind.SoftDrink },
            TaxComponent.InForce(taxes.ComponentsFor(_store.Id), new DateOnly(2026, 12, 24)),
            taxes.ProfileFor(_store.Id),
            pricesIncludeTax,
            currency);
        var cart = new Cart(OrderSource.Web, type, [new CartLine(_meal.Id, 2, [_cola.Id])], new CartTip(10, null));
        return (terms, cart, await new OrderPricer(new TaxCalculator()).PriceAsync(terms, cart, _promo, TestContext.Current.CancellationToken));
    }
}
