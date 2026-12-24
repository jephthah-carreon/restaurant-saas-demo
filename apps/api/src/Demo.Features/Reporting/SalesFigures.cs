using Demo.Platform.Monetary;
using Demo.Platform.Reporting;

namespace Demo.Features.Reporting;

/// <summary>
/// The sales figures of the dashboard and the reports, which are defined here and nowhere else (D12.2 (1)). Amounts are in
/// minor units of <see cref="Currency"/> and are never added up across currencies.
/// </summary>
public sealed record SalesFigures
{
    public required string Currency { get; init; }

    /// <summary>Paid orders. A cancelled or expired one doesn't count.</summary>
    public int Orders { get; init; }

    /// <summary>Times money was given back.</summary>
    public int Refunds { get; init; }

    /// <summary>The items with their choices, before discounts and without tax.</summary>
    public long GrossMinor { get; init; }

    public long DiscountMinor { get; init; }

    /// <summary>What was given back for items, without tax.</summary>
    public long RefundMinor { get; init; }

    /// <summary>The tax, less what of it was given back.</summary>
    public long TaxMinor { get; init; }

    /// <summary>The tips, less what of them was given back.</summary>
    public long TipMinor { get; init; }

    /// <summary>Delivery fees and surcharges without tax, less what of them was given back.</summary>
    public long FeeMinor { get; init; }

    /// <summary>Gross sales less discounts and refunds.</summary>
    public long NetMinor => GrossMinor - DiscountMinor - RefundMinor;

    /// <summary>What was paid less what was given back.</summary>
    public long CollectedMinor => NetMinor + TaxMinor + TipMinor + FeeMinor;

    /// <summary>Net sales for each order; <see langword="null"/> without orders.</summary>
    public Money? AverageOrder => Orders == 0 ? null : Money.Round(Money.FromMinor(NetMinor, Currency).Amount / Orders, Currency);
}

public static class SalesFiguresQueries
{
    /// <summary>The figures of the rows, one for each currency.</summary>
    public static IQueryable<SalesFigures> Totals<T>(this IQueryable<T> rows)
        where T : class, ISalesAmounts => rows
        .GroupBy(row => row.Currency)
        .Select(group => new SalesFigures
        {
            Currency = group.Key,
            Orders = group.Sum(row => row.Orders),
            Refunds = group.Sum(row => row.Refunds),
            GrossMinor = group.Sum(row => row.GrossMinor),
            DiscountMinor = group.Sum(row => row.DiscountMinor),
            RefundMinor = group.Sum(row => row.RefundMinor),
            TaxMinor = group.Sum(row => row.TaxMinor - row.TaxRefundMinor),
            TipMinor = group.Sum(row => row.TipMinor - row.TipRefundMinor),
            FeeMinor = group.Sum(row => row.FeeMinor - row.FeeRefundMinor),
        });
}
