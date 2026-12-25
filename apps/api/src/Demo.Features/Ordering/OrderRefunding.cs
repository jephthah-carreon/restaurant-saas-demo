using Demo.Platform.Monetary;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;

namespace Demo.Features.Ordering;

/// <summary>What a refund gives back.</summary>
/// <param name="Lines">Each line's part, with its taxes.</param>
/// <param name="TipMinor">The part of the tip.</param>
public sealed record RefundPlan(IReadOnlyList<RefundLine> Lines, long TipMinor)
{
    public long TaxMinor => Lines.Sum(line => line.TaxMinor);

    public long AmountMinor => TipMinor + Lines.Sum(line => line.AmountMinor);
}

/// <summary>What can still be given back of an order.</summary>
/// <param name="AmountMinor">All its lines, tax included, without the tip.</param>
/// <param name="TipMinor">The tip.</param>
/// <param name="Quantities">How many are left of each line.</param>
public sealed record RefundLeft(long AmountMinor, long TipMinor, IReadOnlyDictionary<Guid, int> Quantities)
{
    /// <summary>How many are left of a line; 0 when the order has no such line.</summary>
    public int QuantityOf(Guid lineId) => Quantities.GetValueOrDefault(lineId);
}

/// <summary>
/// Works out refunds from the amounts the order was sold at (D10.4 (1)). Each is a part of what earlier ones left, so however
/// an order is given back, its lines, discounts and every tax add up to exactly what was paid.
/// </summary>
/// <remarks>The order's lines with their taxes, and its refunds with their lines and taxes, must be loaded.</remarks>
public static class OrderRefunding
{
    public static RefundLeft LeftOf(Order order)
    {
        var lines = LinesLeft(order);
        var parts = order.Lines.Where(line => line.ParentLineId is not null).ToLookup(line => line.ParentLineId, line => line.Id);
        var worth = lines.ToDictionary(line => line.Id, line => MoneyIn(line) > 0 ? line.Quantity : 0);
        return new(lines.Sum(MoneyIn), TipLeft(order), lines.ToDictionary(line => line.Id, QuantityOf));

        static long MoneyIn(LineLeft line) => line.Net + line.Taxes.Sum(tax => tax.Minor);

        // A combo without money of its own is gone once all of its parts that cost something went back alone.
        int QuantityOf(LineLeft line) => parts.Contains(line.Id) && MoneyIn(line) == 0
            ? Math.Min(line.Quantity, parts[line.Id].Max(id => worth[id]))
            : line.Quantity;
    }

    /// <summary>All that is left, the tip too.</summary>
    public static RefundPlan Everything(Order order) => new(
        [.. LinesLeft(order).Select(line => Back(order, line.Id, line.Quantity, line.Net, line.Taxes)).Where(line => line.Quantity > 0 || line.AmountMinor > 0)],
        TipLeft(order));

    /// <summary>
    /// What was asked with the parts of each combo added, as a combo's money is on its parts: as many of each as of the combo,
    /// without those that went back alone before. A part asked for beside its combo goes back as well.
    /// </summary>
    public static IReadOnlyDictionary<Guid, int> WithParts(Order order, IReadOnlyDictionary<Guid, int> quantities)
    {
        ArgumentNullException.ThrowIfNull(quantities);
        var all = quantities.ToDictionary();
        var given = GivenBack(order);
        foreach (var part in order.Lines.Where(line => line.ParentLineId is not null))
        {
            var withCombo = Math.Min(quantities.GetValueOrDefault(part.ParentLineId!.Value), part.Quantity - given.GetValueOrDefault(part.Id));
            if (withCombo > 0)
            {
                all[part.Id] = all.GetValueOrDefault(part.Id) + withCombo;
            }
        }

        return all;
    }

    /// <summary>Some of the lines.</summary>
    /// <param name="order">The order.</param>
    /// <param name="quantities">How many of each line, a combo's parts included; never more than are left.</param>
    /// <param name="tipMinor">The part of the tip to give back as well.</param>
    public static RefundPlan OfLines(Order order, IReadOnlyDictionary<Guid, int> quantities, long tipMinor)
    {
        ArgumentNullException.ThrowIfNull(quantities);
        var lines = LinesLeft(order);
        return new([.. lines.Where(line => quantities.ContainsKey(line.Id)).Select(line => Part(line, quantities[line.Id]))], tipMinor);

        RefundLine Part(LineLeft line, int quantity)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(quantity, 1, nameof(quantities));
            ArgumentOutOfRangeException.ThrowIfGreaterThan(quantity, line.Quantity, nameof(quantities));
            return Back(order, line.Id, quantity, Share(line.Net), [.. line.Taxes.Select(tax => tax with { Minor = Share(tax.Minor) })]);

            long Share(long minor) => Money.FromMinor(minor, order.Currency).Allocate([quantity, line.Quantity - quantity])[0].Minor;
        }
    }

    /// <summary>An amount, tax included, shared over the prices and each tax, and then over the lines (R3).</summary>
    /// <param name="order">The order.</param>
    /// <param name="amountMinor">The amount; never more than is left without the tip.</param>
    /// <param name="tipMinor">The part of the tip to give back as well.</param>
    public static RefundPlan OfAmount(Order order, long amountMinor, long tipMinor)
    {
        var lines = LinesLeft(order);
        var taxes = lines.SelectMany(line => line.Taxes).Select(tax => tax.Id).Distinct().ToList();
        long[][] left = [[.. lines.Select(line => line.Net)], .. taxes.Select(id => lines.Select(line => line.Taxes.Find(tax => tax.Id == id)?.Minor ?? 0).ToArray())];
        ArgumentOutOfRangeException.ThrowIfLessThan(amountMinor, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(amountMinor, left.Sum(part => part.Sum()));

        var shares = Money.FromMinor(amountMinor, order.Currency).Allocate([.. left.Select(part => (decimal)part.Sum())])
            .Zip(left, (share, part) => share.Allocate([.. part.Select(minor => (decimal)minor)])).ToList();
        return new(
            [
                .. lines.Select((line, index) => Back(order, line.Id, 0, shares[0][index].Minor, [.. taxes.Select((id, tax) => new TaxLeft(id, shares[tax + 1][index].Minor))]))
                    .Where(line => line.AmountMinor > 0),
            ],
            tipMinor);
    }

    private static long TipLeft(Order order) => order.TipMinor - Counted(order).Sum(refund => refund.TipMinor);

    /// <summary>The refunds that hold or gave back money of the order.</summary>
    private static IEnumerable<Refund> Counted(Order order) => order.Refunds.Where(refund => refund.IsOfOrder && refund.Status != RefundStatus.Failed);

    /// <summary>How many of each line were given back, by its id; lines without any are left out.</summary>
    public static IReadOnlyDictionary<Guid, int> GivenBack(Order order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return Counted(order).SelectMany(refund => refund.Lines).Where(line => line.Quantity > 0)
            .GroupBy(line => line.OrderLineId).ToDictionary(lines => lines.Key, lines => lines.Sum(line => line.Quantity));
    }

    private static List<LineLeft> LinesLeft(Order order)
    {
        ArgumentNullException.ThrowIfNull(order);
        var given = Counted(order).SelectMany(refund => refund.Lines).ToLookup(line => line.OrderLineId);
        return
        [
            .. order.Lines.OrderBy(line => line.SortOrder).Select(line => new LineLeft(
                line.Id,
                line.Quantity - given[line.Id].Sum(back => back.Quantity),
                line.TotalMinor - line.DiscountMinor - (order.PricesIncludeTax ? line.Taxes.Sum(tax => tax.TaxMinor) : 0) - given[line.Id].Sum(back => back.AmountMinor - back.TaxMinor),
                [
                    .. line.Taxes.Select(tax => new TaxLeft(
                        tax.OrderTax.Id,
                        tax.TaxMinor - given[line.Id].SelectMany(back => back.Taxes).Where(back => back.OrderTaxId == tax.OrderTax.Id).Sum(back => back.TaxMinor))),
                ])),
        ];
    }

    private static RefundLine Back(Order order, Guid lineId, int quantity, long net, List<TaxLeft> taxes)
    {
        var tax = taxes.Sum(part => part.Minor);
        return new()
        {
            OrderLineId = lineId,
            Quantity = quantity,
            AmountMinor = net + tax,
            TaxMinor = tax,
            Taxes = [.. taxes.Where(part => part.Minor > 0).Select(part => new RefundLineTax { OrderId = order.Id, OrderTaxId = part.Id, TaxMinor = part.Minor })],
        };
    }

    /// <summary>What is left of a line: how many, their price without any tax, and each tax.</summary>
    private sealed record LineLeft(Guid Id, int Quantity, long Net, List<TaxLeft> Taxes);

    private sealed record TaxLeft(Guid Id, long Minor);
}
