using CsCheck;
using Demo.Features.Ordering;
using Demo.Features.Taxes;
using Demo.Platform.Monetary;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Demo.Platform.Taxes;

namespace Demo.UnitTests.Ordering;

/// <summary>What goes back of a paid order, with its exact tax and discount share (D10.4 (1)).</summary>
public sealed class OrderRefundingTests
{
    [Fact]
    public void Everything_goes_back_with_the_tip()
    {
        var order = Make(TaxPresets.Austin, [(2, 3100)], fee: 499, tip: 300);

        var plan = OrderRefunding.Everything(order);

        (plan.AmountMinor, plan.TaxMinor, plan.TipMinor).ShouldBe((order.TotalMinor, order.TaxMinor, 300));
        plan.Lines.Select(line => (line.OrderLineId, line.Quantity)).ShouldBe([(order.Lines[0].Id, 2), (order.Lines[1].Id, 1)]);
    }

    [Fact]
    public void One_of_two_goes_back_with_its_discount_and_tax_share()
    {
        // 31.00 less 10%: 27.90 and 8.25% tax, 2.30. One of the two is 13.95 and 1.15.
        var order = Make(TaxPresets.Austin, [(2, 3100)], discount: 310);

        var plan = OrderRefunding.OfLines(order, Of(order, (0, 1)), tipMinor: 0);

        var line = plan.Lines.ShouldHaveSingleItem();
        (line.Quantity, line.AmountMinor, line.TaxMinor).ShouldBe((1, 1510, 115));
        line.Taxes.ShouldHaveSingleItem().TaxMinor.ShouldBe(115);
        (plan.AmountMinor, plan.TaxMinor, plan.TipMinor).ShouldBe((1510, 115, 0));
    }

    [Fact]
    public void In_Australia_the_gst_inside_the_price_goes_back_with_it()
    {
        var order = Make(TaxPresets.Sydney, [(1, 1100), (1, 2200)]);

        var plan = OrderRefunding.OfLines(order, Of(order, (0, 1)), tipMinor: 0);

        (plan.AmountMinor, plan.TaxMinor).ShouldBe((1100, 100));
    }

    [Fact]
    public void An_amount_is_shared_over_the_prices_and_every_tax()
    {
        var order = Make(TaxPresets.Sydney, [.. Enumerable.Repeat((1, 330L), 20)]);

        var plan = OrderRefunding.OfAmount(order, amountMinor: 500, tipMinor: 0);

        // The GST in 5.00 is 0.45, not twenty times a rounded share.
        (plan.AmountMinor, plan.TaxMinor).ShouldBe((500, 45));
        plan.Lines.ShouldAllBe(line => line.Quantity == 0);
    }

    [Fact]
    public void What_went_back_as_an_amount_does_not_go_back_again_by_line()
    {
        var order = Make(TaxPresets.Sydney, [(2, 2200)]);
        GiveBack(order, OrderRefunding.OfAmount(order, amountMinor: 200, tipMinor: 0));

        OrderRefunding.LeftOf(order).AmountMinor.ShouldBe(2000);
        GiveBack(order, OrderRefunding.OfLines(order, Of(order, (0, 1)), tipMinor: 0));

        order.RefundedMinor.ShouldBe(1200);
        OrderRefunding.LeftOf(order).QuantityOf(order.Lines[0].Id).ShouldBe(1);
        OrderRefunding.Everything(order).AmountMinor.ShouldBe(1000);
    }

    [Fact]
    public void A_failed_refund_and_a_returned_payment_take_nothing_from_what_is_left()
    {
        var order = Make(TaxPresets.Austin, [(1, 2000)], tip: 300);
        var failed = GiveBack(order, OrderRefunding.Everything(order));
        order.Settle(failed, RefundStatus.Failed);
        order.Refunds.Add(new() { PaymentId = Guid.NewGuid(), AmountMinor = 999, Reason = RefundReason.UnusedPayment, BusinessDate = order.BusinessDate, LocalHour = 12 });

        OrderRefunding.LeftOf(order).ShouldSatisfyAllConditions(
            left => left.AmountMinor.ShouldBe(order.TotalMinor - 300),
            left => left.TipMinor.ShouldBe(300),
            left => left.QuantityOf(order.Lines[0].Id).ShouldBe(1));
    }

    [Fact]
    public void Any_row_of_refunds_adds_back_to_exactly_what_was_paid_for_each_tax()
    {
        var steps = Gen.Select(Gen.Int[0, 2], Gen.Double[0, 1], Gen.Double[0, 1]).Array[0, 6];
        var orders = Gen.Select(
            Gen.Select(Gen.Int[1, 4], Gen.Long[0, 1_500]).Array[1, 8], AnyOf([.. TaxPresets.All]), Gen.Long[0, 900], Gen.Long[0, 700], Gen.Double[0, 0.9], Gen.Bool);

        Gen.Select(orders, steps).Sample((made, refunds) =>
        {
            var (items, preset, fee, tip, promo, isCombo) = made;
            if (isCombo)
            {
                // As many of each part as of the combo.
                items = [.. items.Select(item => (items[0].Item1, item.Item2))];
            }

            var subtotal = items.Sum(item => item.Item1 * item.Item2);
            var order = Make(preset, [.. items.Select(item => (item.Item1, item.Item1 * item.Item2))], fee, tip, (long)(subtotal * promo), isCombo);
            if (order.TotalMinor == 0)
            {
                return;
            }

            foreach (var (kind, part, tipPart) in refunds)
            {
                var left = OrderRefunding.LeftOf(order);
                var tipBack = (long)(left.TipMinor * tipPart);
                var line = order.Lines[(int)(part * (order.Lines.Count - 1))];
                var plan = kind switch
                {
                    0 when left.AmountMinor > 0 => OrderRefunding.OfAmount(order, Math.Max(1, (long)(left.AmountMinor * part)), tipBack),
                    1 when left.QuantityOf(line.Id) > 0 => OrderRefunding.OfLines(order, OrderRefunding.WithParts(order, new Dictionary<Guid, int> { [line.Id] = 1 }), tipBack),
                    _ => OrderRefunding.OfLines(order, new Dictionary<Guid, int>(), tipBack),
                };
                plan.Lines.ShouldAllBe(back => back.TaxMinor >= 0 && back.AmountMinor >= back.TaxMinor && back.TaxMinor == back.Taxes.Sum(tax => tax.TaxMinor));
                plan.AmountMinor.ShouldBe(plan.Lines.Sum(back => back.AmountMinor) + plan.TipMinor);
                if (plan.AmountMinor > 0)
                {
                    GiveBack(order, plan);
                }
            }

            var rest = OrderRefunding.Everything(order);
            rest.AmountMinor.ShouldBe(order.TotalMinor - order.RefundedMinor);
            if (rest.AmountMinor > 0)
            {
                GiveBack(order, rest);
            }

            order.RefundedMinor.ShouldBe(order.TotalMinor);
            order.Refunds.Sum(refund => refund.TipMinor).ShouldBe(order.TipMinor);
            foreach (var tax in order.Taxes)
            {
                order.Refunds.SelectMany(refund => refund.Lines).SelectMany(back => back.Taxes).Where(back => back.OrderTaxId == tax.Id).Sum(back => back.TaxMinor)
                    .ShouldBe(tax.TaxMinor);
            }
        }, iter: 1000);
    }

    [Fact]
    public void A_combo_goes_back_with_its_parts_and_a_part_that_went_back_before_does_not_go_again()
    {
        // Two meals for 30.00: burgers 25.14 and colas 4.86, with 8.25% tax: 2.07 and 0.40.
        var order = Make(TaxPresets.Austin, [(2, 0), (2, 2514), (2, 486)], isCombo: true);

        var burger = GiveBack(order, OrderRefunding.OfLines(order, OrderRefunding.WithParts(order, Of(order, (1, 1))), tipMinor: 0));
        (burger.AmountMinor, burger.Lines.ShouldHaveSingleItem().OrderLineId).ShouldBe((1361, order.Lines[1].Id));

        var one = OrderRefunding.WithParts(order, Of(order, (0, 1)));
        one.ShouldBe(Of(order, (0, 1), (1, 1), (2, 1)), ignoreOrder: true);
        GiveBack(order, OrderRefunding.OfLines(order, one, tipMinor: 0));

        var other = OrderRefunding.WithParts(order, Of(order, (0, 1)));
        other.ShouldBe(Of(order, (0, 1), (2, 1)), ignoreOrder: true);
        GiveBack(order, OrderRefunding.OfLines(order, other, tipMinor: 0));
        order.RefundedMinor.ShouldBe(order.TotalMinor);
    }

    [Fact]
    public void A_combo_is_left_only_as_often_as_one_of_its_parts()
    {
        var order = Make(TaxPresets.Austin, [(2, 0), (2, 2514), (2, 486)], isCombo: true);

        GiveBack(order, OrderRefunding.OfLines(order, Of(order, (1, 2), (2, 1)), tipMinor: 0));
        OrderRefunding.LeftOf(order).QuantityOf(order.Lines[0].Id).ShouldBe(1);

        GiveBack(order, OrderRefunding.OfLines(order, Of(order, (2, 1)), tipMinor: 0));
        OrderRefunding.LeftOf(order).QuantityOf(order.Lines[0].Id).ShouldBe(0);
    }

    [Fact]
    public void A_combo_with_only_a_free_part_left_is_not_left()
    {
        var order = Make(TaxPresets.Austin, [(1, 0), (1, 1600), (1, 0)], isCombo: true);

        GiveBack(order, OrderRefunding.OfLines(order, Of(order, (1, 1)), tipMinor: 0));

        OrderRefunding.LeftOf(order).QuantityOf(order.Lines[0].Id).ShouldBe(0);
    }

    [Fact]
    public void A_combo_with_money_of_its_own_is_left_after_its_parts()
    {
        var order = Make(TaxPresets.Austin, [(1, 50), (1, 1600)], isCombo: true);

        GiveBack(order, OrderRefunding.OfLines(order, Of(order, (1, 1)), tipMinor: 0));

        OrderRefunding.LeftOf(order).QuantityOf(order.Lines[0].Id).ShouldBe(1);
    }

    [Fact]
    public void A_part_asked_for_beside_its_combo_goes_back_as_well()
    {
        var order = Make(TaxPresets.Austin, [(3, 0), (3, 3000), (3, 600)], isCombo: true);

        OrderRefunding.WithParts(order, Of(order, (0, 1), (1, 1))).ShouldBe(Of(order, (0, 1), (1, 2), (2, 1)), ignoreOrder: true);
        OrderRefunding.WithParts(order, Of(order, (0, 3), (1, 1)))[order.Lines[1].Id].ShouldBe(4, "more than there are, which is refused");
    }

    [Fact]
    public void An_order_counts_what_is_through_and_lets_go_of_what_failed()
    {
        var order = Make(TaxPresets.Austin, [(2, 2000)]);
        var part = GiveBack(order, OrderRefunding.OfLines(order, Of(order, (0, 1)), tipMinor: 0));
        (order.PaymentStatus, order.RefundedMinor).ShouldBe((PaymentStatus.Paid, part.AmountMinor), "held, and not through yet");

        order.Settle(part, RefundStatus.Succeeded).ShouldBeTrue();
        order.Settle(part, RefundStatus.Succeeded).ShouldBeFalse();
        order.Settle(part, RefundStatus.Pending).ShouldBeFalse();
        order.PaymentStatus.ShouldBe(PaymentStatus.PartiallyRefunded);

        var rest = GiveBack(order, OrderRefunding.Everything(order));
        order.Settle(rest, RefundStatus.Succeeded);
        (order.PaymentStatus, order.RefundedMinor).ShouldBe((PaymentStatus.Refunded, order.TotalMinor));

        // A bank can send it back days after the provider called it done.
        order.Settle(rest, RefundStatus.Failed).ShouldBeTrue();
        order.Settle(rest, RefundStatus.Succeeded).ShouldBeFalse();
        (order.PaymentStatus, order.RefundedMinor).ShouldBe((PaymentStatus.PartiallyRefunded, part.AmountMinor));
    }

    [Fact]
    public void More_than_what_is_left_never_goes_back()
    {
        var order = Make(TaxPresets.Austin, [(1, 2000)]);
        var plan = OrderRefunding.Everything(order);
        GiveBack(order, plan);

        Should.Throw<InvalidOperationException>(() => GiveBack(order, plan));
    }

    private static Refund GiveBack(Order order, RefundPlan plan)
    {
        var refund = new Refund
        {
            PaymentId = Guid.NewGuid(),
            AmountMinor = plan.AmountMinor,
            TipMinor = plan.TipMinor,
            TaxMinor = plan.TaxMinor,
            Reason = RefundReason.Quality,
            BusinessDate = order.BusinessDate,
            LocalHour = order.LocalHour,
            Lines = [.. plan.Lines],
        };
        order.GiveBack(refund);
        return refund;
    }

    private static Dictionary<Guid, int> Of(Order order, params (int Line, int Quantity)[] lines) => lines.ToDictionary(line => order.Lines[line.Line].Id, line => line.Quantity);

    private static Gen<T> AnyOf<T>(params T[] values) => Gen.Int[0, values.Length - 1].Select(index => values[index]);

    /// <summary>A paid order, taxed by the calculator that checkout uses. With <paramref name="isCombo"/>, the first item is a combo of the others.</summary>
    private static Order Make(TaxPreset preset, (int Quantity, long Total)[] items, long fee = 0, long tip = 0, long discount = 0, bool isCombo = false)
    {
        var inclusive = preset.Market == Platform.Tenancy.Market.AU || preset.Currency == "NZD";
        var subtotal = items.Sum(item => item.Total);
        IReadOnlyList<Money> off = subtotal == 0 ? [.. items.Select(_ => Of(0))] : Of(discount).Allocate([.. items.Select(item => (decimal)item.Total)]);
        List<(OrderLineKind Kind, int Quantity, long Total, long Discount, TaxCategoryKind Tax)> lines =
            [.. items.Zip(off, (item, share) => (OrderLineKind.Item, item.Quantity, item.Total, share.Minor, TaxCategoryKind.PreparedFood))];
        if (fee > 0)
        {
            lines.Add((OrderLineKind.DeliveryFee, 1, fee, 0, TaxCategoryKind.DeliveryFee));
        }

        var tax = TaxCalculator.Calculate(new(
            inclusive,
            preset.Currency,
            TaxComponent.InForce(preset.ComponentsFor(Guid.NewGuid()), new DateOnly(2026, 12, 23)),
            [.. lines.Select(line => new TaxableLine(Of(line.Total - line.Discount), line.Tax))]));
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
            ChargesMinor = fee,
            DiscountMinor = discount,
            TaxMinor = tax.Tax.Minor,
            TipMinor = tip,
            TotalMinor = tax.Total.Minor + tip,
        };
        order.MarkPaid(order.PlacedAtUtc, Platform.Audit.ActorType.System);
        order.Taxes.AddRange(tax.Taxes.Select((charge, index) => new OrderTax
        {
            Id = Guid.NewGuid(),
            Code = charge.Code,
            Name = charge.Name,
            Rate = charge.Rate,
            TaxableMinor = charge.Taxable.Minor,
            TaxMinor = charge.Tax.Minor,
            SortOrder = index,
        }));
        var comboId = Guid.NewGuid();
        order.Lines.AddRange(lines.Select((line, index) => new OrderLine
        {
            Id = index == 0 ? comboId : Guid.NewGuid(),
            Kind = !isCombo ? line.Kind : index == 0 ? OrderLineKind.Combo : OrderLineKind.ComboPart,
            ParentLineId = isCombo && index > 0 ? comboId : null,
            Name = "Line",
            Quantity = line.Quantity,
            UnitPriceMinor = line.Total / line.Quantity,
            TotalMinor = line.Total,
            DiscountMinor = line.Discount,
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
