using System.Linq.Expressions;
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

    /// <summary>The figures added up. All of them are in <paramref name="currency"/>.</summary>
    public static SalesFigures Sum(string currency, IEnumerable<SalesFigures> all) => all.Aggregate(
        new SalesFigures { Currency = currency },
        (sum, next) => next.Currency == currency
            ? new()
            {
                Currency = currency,
                Orders = sum.Orders + next.Orders,
                Refunds = sum.Refunds + next.Refunds,
                GrossMinor = sum.GrossMinor + next.GrossMinor,
                DiscountMinor = sum.DiscountMinor + next.DiscountMinor,
                RefundMinor = sum.RefundMinor + next.RefundMinor,
                TaxMinor = sum.TaxMinor + next.TaxMinor,
                TipMinor = sum.TipMinor + next.TipMinor,
                FeeMinor = sum.FeeMinor + next.FeeMinor,
            }
            : throw new ArgumentException($"{next.Currency} can't be added to {currency}.", nameof(all)));
}

/// <summary>The figures of the rows that share a key.</summary>
public sealed record SalesGroup<TKey>
{
    public required TKey Key { get; init; }

    public required SalesFigures Figures { get; init; }
}

public static class SalesFiguresQueries
{
    /// <summary>The figures of the rows, one for each currency.</summary>
    public static IQueryable<SalesFigures> Totals<T>(this IQueryable<T> rows)
        where T : SalesAmounts => rows.TotalsBy(row => row.Currency).Select(group => group.Figures);

    /// <summary>The figures of the rows for each <paramref name="key"/>, which has to have the currency in it.</summary>
    public static IQueryable<SalesGroup<TKey>> TotalsBy<T, TKey>(this IQueryable<T> rows, Expression<Func<T, TKey>> key)
        where T : SalesAmounts => rows
        .GroupBy(key)
        .Select(group => new SalesGroup<TKey>
        {
            Key = group.Key,
            Figures = new()
            {
                Currency = group.Max(row => row.Currency)!,
                Orders = group.Sum(row => row.Orders),
                Refunds = group.Sum(row => row.Refunds),
                GrossMinor = group.Sum(row => row.GrossMinor),
                DiscountMinor = group.Sum(row => row.DiscountMinor),
                RefundMinor = group.Sum(row => row.RefundMinor),
                TaxMinor = group.Sum(row => row.TaxMinor - row.TaxRefundMinor),
                TipMinor = group.Sum(row => row.TipMinor - row.TipRefundMinor),
                FeeMinor = group.Sum(row => row.FeeMinor - row.FeeRefundMinor),
            },
        });

    /// <summary>What was sold of each product, for each currency. The names are not in the rows.</summary>
    public static IQueryable<ProductFigures> Totals(this IQueryable<ProductAmounts> rows, ComboCounting combos) => combos == ComboCounting.Whole ? rows
        .GroupBy(row => new { row.SoldAsId, row.Currency })
        .Select(group => new ProductFigures
        {
            Currency = group.Key.Currency,
            MenuItemId = group.Key.SoldAsId,
            Quantity = group.Sum(row => row.MenuItemId == row.SoldAsId ? row.Quantity : 0),
            RefundedQuantity = group.Sum(row => row.MenuItemId == row.SoldAsId ? row.RefundedQuantity : 0),
            GrossMinor = group.Sum(row => row.GrossMinor),
            DiscountMinor = group.Sum(row => row.DiscountMinor),
            RefundMinor = group.Sum(row => row.RefundMinor),
        }) : rows
        .GroupBy(row => new { row.MenuItemId, row.Currency })
        .Select(group => new ProductFigures
        {
            Currency = group.Key.Currency,
            MenuItemId = group.Key.MenuItemId,
            Quantity = group.Sum(row => row.Quantity),
            RefundedQuantity = group.Sum(row => row.RefundedQuantity),
            GrossMinor = group.Sum(row => row.GrossMinor),
            DiscountMinor = group.Sum(row => row.DiscountMinor),
            RefundMinor = group.Sum(row => row.RefundMinor),
        });

    /// <summary>What was charged of each tax at each rate, for each currency.</summary>
    public static IQueryable<TaxFigures> Totals(this IQueryable<TaxAmounts> rows) => rows
        .GroupBy(row => new { row.Code, row.Rate, row.Currency })
        .Select(group => new TaxFigures
        {
            Currency = group.Key.Currency,
            Code = group.Key.Code,
            Rate = group.Key.Rate,
            Name = group.Max(row => row.Name)!,
            TaxableMinor = group.Sum(row => row.TaxableMinor),
            TaxMinor = group.Sum(row => row.TaxMinor),
            TaxableRefundMinor = group.Sum(row => row.TaxableRefundMinor),
            TaxRefundMinor = group.Sum(row => row.TaxRefundMinor),
        });
}
