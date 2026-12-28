using CsCheck;
using Demo.Features.Ordering;
using Demo.Features.Taxes;
using Demo.Platform.Monetary;
using Demo.Platform.Ordering;
using Demo.Platform.Taxes;

namespace Demo.UnitTests.Ordering;

/// <summary>An unpaid order gets cheaper by its own copied prices and rates.</summary>
public sealed class OrderDiscountingTests
{
    [Fact]
    public void A_discount_comes_off_the_items_and_their_tax_and_leaves_delivery_and_tip()
    {
        var order = Make(TaxPresets.Austin, [(2000, TaxCategoryKind.PreparedFood), (1000, TaxCategoryKind.NonTaxable)], fee: 499, tip: 300);

        OrderDiscounting.TakeOff(order, Money.FromMinor(600, "USD"));

        order.Lines.Select(line => line.DiscountMinor).ShouldBe([400, 200, 0]);
        (order.SubtotalMinor, order.DiscountMinor, order.ChargesMinor, order.TipMinor).ShouldBe((3000, 600, 499, 300));
        // 8.25% of 16.00 and 4.99.
        order.Taxes.ShouldHaveSingleItem().TaxableMinor.ShouldBe(2099);
        (order.TaxMinor, order.TotalMinor).ShouldBe((173, 3372));
    }

    [Theory]
    [InlineData("Austin", 1500, 124)]
    [InlineData("Sydney", 1500, 136)]
    public void A_combo_is_discounted_on_its_parts(string preset, long taxable, long tax)
    {
        // The combo's own line holds no money.
        var order = Make(
            preset == "Austin" ? TaxPresets.Austin : TaxPresets.Sydney,
            [(0, TaxCategoryKind.PreparedFood), (2500, TaxCategoryKind.PreparedFood), (500, TaxCategoryKind.NonTaxable)]);

        OrderDiscounting.TakeOff(order, Money.FromMinor(1200, order.Currency));

        order.Lines.Select(line => line.DiscountMinor).ShouldBe([0, 1000, 200]);
        order.SubtotalMinor.ShouldBe(3000);
        order.TaxMinor.ShouldBe(tax);
        order.TotalMinor.ShouldBe(order.PricesIncludeTax ? 1800 : 1800 + tax);
        order.Taxes[0].TaxableMinor.ShouldBeInRange(taxable - tax, taxable);
    }

    [Fact]
    public void A_surcharge_shrinks_with_the_items()
    {
        var order = Make(TaxPresets.Sydney, [(4000, TaxCategoryKind.PreparedFood)], surchargePercent: 10);

        OrderDiscounting.TakeOff(order, Money.FromMinor(1000, "AUD"));

        order.Lines.Select(line => (line.Kind, line.TotalMinor, line.UnitPriceMinor, line.DiscountMinor)).ShouldBe(
            [(OrderLineKind.Item, 4000, 4000, 1000), (OrderLineKind.Surcharge, 300, 300, 0)]);
        (order.ChargesMinor, order.TaxMinor, order.TotalMinor).ShouldBe((300, 300, 3300));
    }

    [Fact]
    public void A_line_taxed_in_part_keeps_its_proportions()
    {
        var order = Make(TaxPresets.Austin, [(2500, TaxCategoryKind.PreparedFood)]);
        (order.Lines[0].Taxes[0].TaxableMinor, order.Taxes[0].TaxableMinor) = (2000, 2000);

        OrderDiscounting.TakeOff(order, Money.FromMinor(500, "USD"));

        order.Taxes[0].TaxableMinor.ShouldBe(1600);
        (order.TaxMinor, order.TotalMinor).ShouldBe((132, 2132));
    }

    [Fact]
    public void Everything_can_come_off_but_never_more()
    {
        var order = Make(TaxPresets.Austin, [(2000, TaxCategoryKind.PreparedFood)], fee: 499, surchargePercent: 10);
        OrderDiscounting.ItemsOf(order).Minor.ShouldBe(2000);

        Should.Throw<ArgumentOutOfRangeException>(() => OrderDiscounting.TakeOff(order, Money.FromMinor(2001, "USD")));
        Should.Throw<ArgumentOutOfRangeException>(() => OrderDiscounting.TakeOff(order, Money.FromMinor(0, "USD")));
        OrderDiscounting.TakeOff(order, Money.FromMinor(2000, "USD"));

        OrderDiscounting.ItemsOf(order).Minor.ShouldBe(0);
        (order.ChargesMinor, order.TaxMinor, order.TotalMinor).ShouldBe((499, 41, 540));
    }

    [Fact]
    public void A_discounted_order_is_what_it_would_have_been_with_that_discount_from_the_start()
    {
        var kinds = AnyOf(TaxCategoryKind.PreparedFood, TaxCategoryKind.SoftDrink, TaxCategoryKind.NonTaxable);
        var orders = Gen.Select(Gen.Select(Gen.Long[1, 5_000], kinds).Array[1, 12], AnyOf([.. TaxPresets.All]), Gen.Long[0, 900], Gen.Double[0, 1], AnyOf(0m, 1.5m, 10m));

        orders.Sample((items, preset, fee, part, surcharge) =>
        {
            var off = Math.Clamp((long)(items.Sum(item => item.Item1) * part), 1, items.Sum(item => item.Item1));
            var order = Make(preset, items, fee: fee, surchargePercent: surcharge, tip: 250);

            OrderDiscounting.TakeOff(order, Money.FromMinor(off, preset.Currency));

            var expected = Make(preset, items, fee: fee, surchargePercent: surcharge, tip: 250, discount: off);
            (order.DiscountMinor, order.TaxMinor, order.TotalMinor).ShouldBe((expected.DiscountMinor, expected.TaxMinor, expected.TotalMinor));
            order.Lines.Select(line => line.DiscountMinor).ShouldBe(expected.Lines.Select(line => line.DiscountMinor));
            order.Taxes.Select(tax => (tax.TaxableMinor, tax.TaxMinor)).ShouldBe(expected.Taxes.Select(tax => (tax.TaxableMinor, tax.TaxMinor)));
            order.Lines.SelectMany(line => line.Taxes).Select(share => (share.TaxableMinor, share.TaxMinor))
                .Where(share => share.TaxableMinor > 0)
                .ShouldBe(expected.Lines.SelectMany(line => line.Taxes).Select(share => (share.TaxableMinor, share.TaxMinor)).Where(share => share.TaxableMinor > 0));
        }, iter: 500);
    }

    [Fact]
    public void A_discount_on_top_of_a_promo_code_taxes_what_is_left_and_adds_up()
    {
        var orders = Gen.Select(Gen.Long[2, 5_000].Array[1, 8], AnyOf([.. TaxPresets.All]), Gen.Double[0, 0.9], Gen.Double[0, 1], AnyOf(0m, 1.5m, 10m));

        orders.Sample((amounts, preset, promo, comp, surcharge) =>
        {
            var code = (long)(amounts.Sum() * promo);
            var order = Make(preset, [.. amounts.Select(amount => (amount, TaxCategoryKind.PreparedFood))], surchargePercent: surcharge, discount: code);
            var off = Math.Clamp((long)((amounts.Sum() - code) * comp), 1, amounts.Sum() - code);

            OrderDiscounting.TakeOff(order, Money.FromMinor(off, preset.Currency));

            order.DiscountMinor.ShouldBe(code + off);
            order.Lines.Sum(line => line.DiscountMinor).ShouldBe(order.DiscountMinor);
            order.Lines.ShouldAllBe(line => line.DiscountMinor >= 0 && line.DiscountMinor <= line.TotalMinor);
            order.Taxes.ShouldAllBe(tax => tax.TaxMinor == order.Lines.SelectMany(line => line.Taxes).Where(share => share.OrderTax == tax).Sum(share => share.TaxMinor));
            order.TaxMinor.ShouldBe(order.Taxes.Sum(tax => tax.TaxMinor));
            order.TotalMinor.ShouldBe(order.SubtotalMinor + order.ChargesMinor - order.DiscountMinor + (order.PricesIncludeTax ? 0 : order.TaxMinor));
        }, iter: 500);
    }

    private static Gen<T> AnyOf<T>(params T[] values) => Gen.Int[0, values.Length - 1].Select(index => values[index]);

    /// <summary>An order taxed by the calculator that checkout uses.</summary>
    private static Order Make(
        TaxPreset preset, (long Amount, TaxCategoryKind Kind)[] items, long fee = 0, decimal surchargePercent = 0, long tip = 0, long discount = 0)
    {
        var inclusive = preset.Market == Platform.Tenancy.Market.AU || preset.Currency == "NZD";
        var subtotal = items.Sum(item => item.Amount);
        var off = Of(discount).Allocate([.. items.Select(item => (decimal)item.Amount)]);
        List<(OrderLineKind Kind, long Total, long Discount, TaxCategoryKind Tax)> lines =
            [.. items.Zip(off, (item, share) => (OrderLineKind.Item, item.Amount, share.Minor, item.Kind))];
        if (fee > 0)
        {
            lines.Add((OrderLineKind.DeliveryFee, fee, 0, TaxCategoryKind.DeliveryFee));
        }

        if (surchargePercent > 0)
        {
            lines.Add((OrderLineKind.Surcharge, Money.Round(Of(subtotal - discount).Amount * surchargePercent / 100, preset.Currency).Minor, 0, TaxCategoryKind.Surcharge));
        }

        var tax = TaxCalculator.Calculate(new(
            inclusive,
            preset.Currency,
            TaxComponent.InForce(preset.ComponentsFor(Guid.NewGuid()), new DateOnly(2026, 12, 23)),
            [.. lines.Select(line => new TaxableLine(Of(line.Total - line.Discount), line.Tax))]));
        var charges = lines.Where(line => line.Kind != OrderLineKind.Item).Sum(line => line.Total);
        var order = new Order
        {
            MenuId = Guid.NewGuid(),
            Number = 1,
            BusinessDate = new(2026, 12, 23),
            LocalHour = 12,
            PlacedAtUtc = new(2026, 12, 23, 18, 0, 0, DateTimeKind.Utc),
            Source = OrderSource.Web,
            Type = fee > 0 ? OrderType.Delivery : OrderType.Pickup,
            Currency = preset.Currency,
            PricesIncludeTax = inclusive,
            SubtotalMinor = subtotal,
            ChargesMinor = charges,
            DiscountMinor = discount,
            TaxMinor = tax.Tax.Minor,
            TipMinor = tip,
            TotalMinor = tax.Total.Minor + tip,
        };
        order.Taxes.AddRange(tax.Taxes.Select((charge, index) => new OrderTax
        {
            Code = charge.Code,
            Name = charge.Name,
            Rate = charge.Rate,
            TaxableMinor = charge.Taxable.Minor,
            TaxMinor = charge.Tax.Minor,
            SortOrder = index,
        }));
        order.Lines.AddRange(lines.Select((line, index) => new OrderLine
        {
            Kind = line.Kind,
            Name = "Line",
            Quantity = 1,
            UnitPriceMinor = line.Total,
            TotalMinor = line.Total,
            DiscountMinor = line.Discount,
            SurchargePercent = line.Kind == OrderLineKind.Surcharge ? surchargePercent : null,
            SortOrder = index,
            Taxes =
            [
                .. tax.Taxes.Zip(order.Taxes).Where(pair => pair.First.ByLine[index].Applies).Select(pair => new OrderLineTax
                {
                    OrderTax = pair.Second,
                    UndiscountedMinor = line.Total,
                    TaxableMinor = pair.First.ByLine[index].Taxable.Minor,
                    TaxMinor = pair.First.ByLine[index].Tax.Minor,
                }),
            ],
        }));
        return order;

        Money Of(long minor) => Money.FromMinor(minor, preset.Currency);
    }
}
