using System.ComponentModel;
using Demo.Features.Reporting;
using Demo.Platform.Monetary;
using Demo.Platform.Ordering;

namespace Demo.Api.Reports;

/// <summary>What the dashboard shows for a period and stores.</summary>
/// <param name="From">The first trading day.</param>
/// <param name="To">The last trading day.</param>
/// <param name="ChangesUpTo">Up to when changes to orders are counted. Null when the older days aren't added up yet, which happens once, after an update.</param>
/// <param name="TrendStep">How long a step of the trend is.</param>
/// <param name="Currencies">The sales, apart for each currency; amounts in two currencies are never added up. The restaurant's own is always there.</param>
[ImmutableObject(true)]
public sealed record DashboardResponse(
    DateOnly From, DateOnly To, DateTimeOffset? ChangesUpTo, TrendStep TrendStep, IReadOnlyList<CurrencySalesResponse> Currencies)
{
    internal static DashboardResponse Of(Dashboard dashboard) => new(
        dashboard.From, dashboard.To, Utc(dashboard.ChangesUpToUtc), dashboard.Step, [.. dashboard.Currencies.Select(sales => CurrencySalesResponse.Of(sales, dashboard.Stores))]);

    internal static DateTimeOffset? Utc(DateTime? utc) => utc is { } at ? new(at, TimeSpan.Zero) : null;
}

/// <summary>The sales in one currency.</summary>
/// <param name="Currency">Its ISO 4217 code.</param>
/// <param name="Figures">All of the period.</param>
/// <param name="Before">The same figures for the days the period is compared with. Null when that wasn't asked for, and while the summaries don't have those days yet.</param>
/// <param name="Trend">Every step of the period so far, also those without sales.</param>
/// <param name="BySource">For each source that sold something.</param>
/// <param name="ByType">For each order type that was sold.</param>
/// <param name="ByStore">For each store, also those without sales.</param>
/// <param name="ByHour">For each hour of a weekday with sales; an hour that isn't here had none.</param>
/// <param name="Taxes">For each tax at each rate.</param>
public sealed record CurrencySalesResponse(
    string Currency,
    SalesFiguresResponse Figures,
    SalesFiguresResponse? Before,
    IReadOnlyList<TrendPointResponse> Trend,
    IReadOnlyList<SourceSalesResponse> BySource,
    IReadOnlyList<TypeSalesResponse> ByType,
    IReadOnlyList<StoreSalesResponse> ByStore,
    IReadOnlyList<HourSalesResponse> ByHour,
    IReadOnlyList<TaxSalesResponse> Taxes)
{
    internal static CurrencySalesResponse Of(CurrencySales sales, IReadOnlyList<ReportStore> stores)
    {
        var currency = sales.Figures.Currency;
        return new(
            currency,
            SalesFiguresResponse.Of(sales.Figures),
            sales.Before is null ? null : SalesFiguresResponse.Of(sales.Before),
            [.. sales.Trend.Select(point => new TrendPointResponse(point.Start, point.Hour, point.IsPartial, Net(point.Figures), point.Figures.Orders))],
            [.. sales.Sources.Select(row => new SourceSalesResponse(row.Key, Net(row.Figures), row.Figures.Orders))],
            [.. sales.Types.Select(row => new TypeSalesResponse(row.Key, Net(row.Figures), row.Figures.Orders))],
            [.. sales.Stores.Zip(stores, (row, store) => new StoreSalesResponse(row.Key, store.Name, Net(row.Figures), row.Figures.Orders))],
            [.. sales.Hours.Select(row => new HourSalesResponse(row.Key.Weekday, row.Key.Hour, Net(row.Figures), row.Figures.Orders))],
            [.. sales.Taxes.Select(tax => new TaxSalesResponse(tax.Code, tax.Name, tax.Rate, Money.FromMinor(tax.TaxMinor - tax.TaxRefundMinor, currency)))]);
    }

    private static Money Net(SalesFigures figures) => Money.FromMinor(figures.NetMinor, figures.Currency);
}

/// <summary>The sales figures. Every amount but <paramref name="Tax"/> and <paramref name="Collected"/> is without tax.</summary>
/// <param name="Orders">Paid orders. Cancelled and expired ones don't count.</param>
/// <param name="GrossSales">The items with their choices, before discounts.</param>
/// <param name="Discounts">What was taken off.</param>
/// <param name="Refunds">What was given back for items, on the day it was given back.</param>
/// <param name="RefundCount">How many times money was given back.</param>
/// <param name="NetSales">Gross sales less discounts and refunds.</param>
/// <param name="Tax">The tax, less what of it was given back.</param>
/// <param name="Tips">The tips, less what of them was given back.</param>
/// <param name="Fees">Delivery fees and surcharges, less what of them was given back.</param>
/// <param name="Collected">Net sales, tax, tips and fees together.</param>
/// <param name="AverageOrder">Net sales for each order. Null without orders.</param>
public sealed record SalesFiguresResponse(
    int Orders,
    Money GrossSales,
    Money Discounts,
    Money Refunds,
    int RefundCount,
    Money NetSales,
    Money Tax,
    Money Tips,
    Money Fees,
    Money Collected,
    Money? AverageOrder)
{
    internal static SalesFiguresResponse Of(SalesFigures figures)
    {
        return new(
            figures.Orders,
            Amount(figures.GrossMinor),
            Amount(figures.DiscountMinor),
            Amount(figures.RefundMinor),
            figures.Refunds,
            Amount(figures.NetMinor),
            Amount(figures.TaxMinor),
            Amount(figures.TipMinor),
            Amount(figures.FeeMinor),
            Amount(figures.CollectedMinor),
            figures.AverageOrder);

        Money Amount(long minor) => Money.FromMinor(minor, figures.Currency);
    }
}

/// <summary>One step of the trend.</summary>
/// <param name="Start">Its first trading day.</param>
/// <param name="Hour">The hour on the store's clock, 0 to 23, when the steps are hours. They come in the order of the trading day.</param>
/// <param name="IsPartial">The step isn't over yet, or the period has only a part of it.</param>
/// <param name="NetSales">Its net sales.</param>
/// <param name="Orders">Its paid orders.</param>
public sealed record TrendPointResponse(DateOnly Start, int? Hour, bool IsPartial, Money NetSales, int Orders);

/// <summary>What was sold through one source.</summary>
public sealed record SourceSalesResponse(OrderSource Source, Money NetSales, int Orders);

/// <summary>What was sold as one order type.</summary>
public sealed record TypeSalesResponse(OrderType Type, Money NetSales, int Orders);

/// <summary>What one store sold.</summary>
public sealed record StoreSalesResponse(Guid StoreId, string Name, Money NetSales, int Orders);

/// <summary>What was sold in one hour of a weekday.</summary>
/// <param name="Weekday">The weekday of the trading day, so an hour after midnight can belong to the day before.</param>
/// <param name="Hour">The hour on the store's clock, 0 to 23.</param>
/// <param name="NetSales">Its net sales.</param>
/// <param name="Orders">Its paid orders.</param>
public sealed record HourSalesResponse(DayOfWeek Weekday, int Hour, Money NetSales, int Orders);

/// <summary>What was charged of one tax, less what was given back.</summary>
/// <param name="Code">Which tax it is.</param>
/// <param name="Name">What receipts call it.</param>
/// <param name="Rate">The rate as a fraction.</param>
/// <param name="Tax">The tax.</param>
public sealed record TaxSalesResponse(string Code, string Name, decimal Rate, Money Tax);

/// <summary>What sold the most in a period.</summary>
/// <param name="From">The first trading day.</param>
/// <param name="To">The last trading day.</param>
/// <param name="ChangesUpTo">Up to when changes to orders are counted. Null when the older days aren't added up yet.</param>
/// <param name="Products">The items, the most first, for one currency after the other.</param>
[ImmutableObject(true)]
public sealed record TopProductsResponse(DateOnly From, DateOnly To, DateTimeOffset? ChangesUpTo, IReadOnlyList<ProductSalesResponse> Products);

/// <summary>What was sold of one item.</summary>
/// <param name="MenuItemId">The item.</param>
/// <param name="Name">Its name now.</param>
/// <param name="Quantity">How many were sold, less how many were given back.</param>
/// <param name="NetSales">Gross sales less discounts and refunds, without tax.</param>
public sealed record ProductSalesResponse(Guid MenuItemId, string Name, int Quantity, Money NetSales)
{
    internal static ProductSalesResponse Of(ProductFigures product) => new(
        product.MenuItemId, product.Name, product.Quantity - product.RefundedQuantity, Money.FromMinor(product.NetMinor, product.Currency));
}
