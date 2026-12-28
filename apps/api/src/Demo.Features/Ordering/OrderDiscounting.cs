using Demo.Platform.Monetary;
using Demo.Platform.Ordering;

namespace Demo.Features.Ordering;

/// <summary>Takes something off an order that isn't paid yet, by its own copied prices and rates: the menu and the taxes may have changed since (D1.10).</summary>
public static class OrderDiscounting
{
    /// <summary>What the items come to after the discounts so far, which is the most a discount can take off.</summary>
    public static Money ItemsOf(Order order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return Money.FromMinor(order.Lines.Where(IsSold).Sum(NetOf), order.Currency);
    }

    /// <summary>
    /// Shares the amount between the items and works out the tax again. A surcharge is a percent of the items, so it shrinks
    /// with them; the delivery fee and the tip stay.
    /// </summary>
    /// <remarks>The order's lines with their taxes, and its taxes, must be loaded.</remarks>
    public static void TakeOff(Order order, Money off)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(off);
        var items = ItemsOf(order);
        ArgumentOutOfRangeException.ThrowIfLessThan(off.Minor, 1, nameof(off));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(off.Minor, items.Minor, nameof(off));

        var before = order.Lines.ToDictionary(line => line, NetOf);
        var sold = order.Lines.FindAll(IsSold);
        foreach (var (line, share) in sold.Zip(off.Allocate([.. sold.Select(line => (decimal)NetOf(line))])))
        {
            line.DiscountMinor += share.Minor;
        }

        foreach (var surcharge in order.Lines.Where(line => line.Kind == OrderLineKind.Surcharge))
        {
            // Its amount is rounded already, so its percent is what gives the cent it would have had from the start.
            surcharge.TotalMinor = surcharge.SurchargePercent is { } percent
                ? Money.Round((items - off).Amount * percent / 100, order.Currency).Minor
                : Scaled(surcharge.TotalMinor, (items - off).Minor, items.Minor, order.Currency).Minor;
            surcharge.UnitPriceMinor = surcharge.TotalMinor;
        }

        var shares = order.Lines.SelectMany(line => line.Taxes.Select(share => (Line: line, Share: share))).ToList();
        foreach (var (line, share) in shares)
        {
            // A choice can be taxed unlike its item, so a tax may apply to a part of the line only.
            share.TaxableMinor = Scaled(share.TaxableMinor, NetOf(line), before[line], order.Currency).Minor;
        }

        foreach (var tax in order.Taxes)
        {
            var taxed = shares.FindAll(pair => pair.Share.OrderTax == tax);
            IReadOnlyList<decimal> exact = [.. taxed.Select(pair => ExactTax(order, pair.Line, pair.Share))];
            var rounded = Money.Round(exact.Sum(), order.Currency);
            foreach (var (pair, part) in taxed.Count == 0 ? [] : taxed.Zip(rounded.Allocate(exact)))
            {
                pair.Share.TaxMinor = part.Minor;
            }

            tax.TaxableMinor = taxed.Sum(pair => pair.Share.TaxableMinor);
            tax.TaxMinor = rounded.Minor;
        }

        order.DiscountMinor += off.Minor;
        order.ChargesMinor = order.Lines.Where(line => !IsSold(line)).Sum(line => line.TotalMinor);
        order.TaxMinor = order.Taxes.Sum(tax => tax.TaxMinor);
        order.TotalMinor = order.SubtotalMinor + order.ChargesMinor - order.DiscountMinor + order.TipMinor + (order.PricesIncludeTax ? 0 : order.TaxMinor);
    }

    private static bool IsSold(OrderLine line) => line.Kind is not (OrderLineKind.DeliveryFee or OrderLineKind.Surcharge);

    private static long NetOf(OrderLine line) => line.TotalMinor - line.DiscountMinor;

    private static Money Scaled(long minor, long part, long whole, string currency) =>
        whole == 0 ? Money.Zero(currency) : Money.Round(Money.FromMinor(minor, currency).Amount * part / whole, currency);

    /// <summary>The tax before rounding, as <see cref="Taxes.TaxCalculator"/> has it: taxes inside a price share the same net amount.</summary>
    private static decimal ExactTax(Order order, OrderLine line, OrderLineTax share)
    {
        var taxable = Money.FromMinor(share.TaxableMinor, order.Currency).Amount;
        return order.PricesIncludeTax
            ? taxable * share.OrderTax.Rate / (1 + line.Taxes.Sum(other => other.OrderTax.Rate))
            : taxable * share.OrderTax.Rate;
    }
}
