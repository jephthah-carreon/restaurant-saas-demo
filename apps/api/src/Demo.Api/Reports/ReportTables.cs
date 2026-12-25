using System.ComponentModel;
using Demo.Features.Reporting;
using Demo.Platform.Monetary;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;

namespace Demo.Api.Reports;

/// <summary>The sales of each trading day.</summary>
/// <param name="From">The first trading day.</param>
/// <param name="To">The last trading day.</param>
/// <param name="ChangesUpTo">Up to when changes to orders are counted. Null when the older days aren't added up yet.</param>
/// <param name="Currencies">The sales, apart for each currency. The restaurant's own is always there.</param>
[ImmutableObject(true)]
public sealed record DayReportResponse(DateOnly From, DateOnly To, DateTimeOffset? ChangesUpTo, IReadOnlyList<CurrencyDaysResponse> Currencies)
{
    internal static DayReportResponse Of(DayReport report) => new(
        report.From,
        report.To,
        DashboardResponse.Utc(report.ChangesUpToUtc),
        [.. report.Currencies.Select(sales => new CurrencyDaysResponse(
            sales.Total.Currency,
            SalesFiguresResponse.Of(sales.Total),
            [.. sales.Days.Select(day => new DaySalesResponse(day.Day, SalesFiguresResponse.Of(day.Figures)))]))]);
}

/// <summary>The days in one currency.</summary>
/// <param name="Currency">Its ISO 4217 code.</param>
/// <param name="Total">All of the period.</param>
/// <param name="Days">Every day so far, also those without sales.</param>
public sealed record CurrencyDaysResponse(string Currency, SalesFiguresResponse Total, IReadOnlyList<DaySalesResponse> Days);

/// <summary>The sales of one trading day.</summary>
public sealed record DaySalesResponse(DateOnly Day, SalesFiguresResponse Figures);

/// <summary>The sales of each item.</summary>
/// <param name="From">The first trading day.</param>
/// <param name="To">The last trading day.</param>
/// <param name="ChangesUpTo">Up to when changes to orders are counted. Null when the older days aren't added up yet.</param>
/// <param name="Currencies">The items, apart for each currency something was sold in.</param>
[ImmutableObject(true)]
public sealed record ProductReportResponse(DateOnly From, DateOnly To, DateTimeOffset? ChangesUpTo, IReadOnlyList<CurrencyProductsResponse> Currencies)
{
    internal static ProductReportResponse Of(ProductSales report) => new(
        report.From,
        report.To,
        DashboardResponse.Utc(report.ChangesUpToUtc),
        [.. report.Products.GroupBy(product => product.Currency).Select(group => new CurrencyProductsResponse(
            group.Key,
            Amounts(group.Key, [.. group]),
            [.. group.Select(product => new ProductRowResponse(product.MenuItemId, product.Name, Amounts(group.Key, [product])))]))]);

    private static ProductAmountsResponse Amounts(string currency, IReadOnlyList<ProductFigures> products)
    {
        return new(
            products.Sum(product => product.Quantity),
            products.Sum(product => product.RefundedQuantity),
            Sum(product => product.GrossMinor),
            Sum(product => product.DiscountMinor),
            Sum(product => product.RefundMinor),
            Sum(product => product.NetMinor));

        Money Sum(Func<ProductFigures, long> minor) => Money.FromMinor(products.Sum(minor), currency);
    }
}

/// <summary>The items in one currency.</summary>
/// <param name="Currency">Its ISO 4217 code.</param>
/// <param name="Total">All items together.</param>
/// <param name="Products">Each item, the most net sales first.</param>
public sealed record CurrencyProductsResponse(string Currency, ProductAmountsResponse Total, IReadOnlyList<ProductRowResponse> Products);

/// <summary>One item.</summary>
/// <param name="MenuItemId">The item.</param>
/// <param name="Name">Its name now.</param>
/// <param name="Amounts">What was sold of it.</param>
public sealed record ProductRowResponse(Guid MenuItemId, string Name, ProductAmountsResponse Amounts);

/// <summary>What was sold, without tax.</summary>
/// <param name="Sold">How many were sold.</param>
/// <param name="Returned">How many of them were given back.</param>
/// <param name="GrossSales">With the choices, before discounts.</param>
/// <param name="Discounts">What was taken off.</param>
/// <param name="Refunds">What was given back, on the day it was given back.</param>
/// <param name="NetSales">Gross sales less discounts and refunds.</param>
public sealed record ProductAmountsResponse(int Sold, int Returned, Money GrossSales, Money Discounts, Money Refunds, Money NetSales);

/// <summary>What was charged of each tax.</summary>
/// <param name="From">The first trading day.</param>
/// <param name="To">The last trading day.</param>
/// <param name="ChangesUpTo">Up to when changes to orders are counted. Null when the older days aren't added up yet.</param>
/// <param name="Currencies">The taxes, apart for each currency something was taxed in.</param>
[ImmutableObject(true)]
public sealed record TaxReportResponse(DateOnly From, DateOnly To, DateTimeOffset? ChangesUpTo, IReadOnlyList<CurrencyTaxesResponse> Currencies)
{
    internal static TaxReportResponse Of(TaxReport report) => new(
        report.From,
        report.To,
        DashboardResponse.Utc(report.ChangesUpToUtc),
        [.. report.Taxes.GroupBy(tax => tax.Currency).Select(group => new CurrencyTaxesResponse(
            group.Key,
            Money.FromMinor(group.Sum(tax => tax.TaxMinor), group.Key),
            Money.FromMinor(group.Sum(tax => tax.TaxRefundMinor), group.Key),
            Money.FromMinor(group.Sum(tax => tax.TaxMinor - tax.TaxRefundMinor), group.Key),
            [.. group.Select(TaxRowResponse.Of)]))]);
}

/// <summary>The taxes in one currency.</summary>
/// <param name="Currency">Its ISO 4217 code.</param>
/// <param name="Collected">All taxes on what was sold.</param>
/// <param name="Refunded">What of them was given back.</param>
/// <param name="Left">What is left.</param>
/// <param name="Taxes">Each tax at each rate. Several can be on the same sale, so what they are on isn't added up.</param>
public sealed record CurrencyTaxesResponse(string Currency, Money Collected, Money Refunded, Money Left, IReadOnlyList<TaxRowResponse> Taxes);

/// <summary>One tax at one rate.</summary>
/// <param name="Code">Which tax it is.</param>
/// <param name="Name">What receipts call it.</param>
/// <param name="Rate">The rate as a fraction.</param>
/// <param name="TaxableSales">The sales it is on, without tax and less what was given back.</param>
/// <param name="Collected">What was charged.</param>
/// <param name="Refunded">What of it was given back.</param>
/// <param name="Left">What is left.</param>
public sealed record TaxRowResponse(string Code, string Name, decimal Rate, Money TaxableSales, Money Collected, Money Refunded, Money Left)
{
    internal static TaxRowResponse Of(TaxFigures tax) => new(
        tax.Code,
        tax.Name,
        tax.Rate,
        Money.FromMinor(tax.TaxableMinor - tax.TaxableRefundMinor, tax.Currency),
        Money.FromMinor(tax.TaxMinor, tax.Currency),
        Money.FromMinor(tax.TaxRefundMinor, tax.Currency),
        Money.FromMinor(tax.TaxMinor - tax.TaxRefundMinor, tax.Currency));
}

/// <summary>What was given back and why, and what was taken off before paying.</summary>
/// <param name="From">The first trading day.</param>
/// <param name="To">The last trading day.</param>
/// <param name="ChangesUpTo">Up to when changes to orders are counted.</param>
/// <param name="Currencies">The amounts, apart for each currency. The restaurant's own is always there.</param>
[ImmutableObject(true)]
public sealed record RefundReportResponse(DateOnly From, DateOnly To, DateTimeOffset ChangesUpTo, IReadOnlyList<CurrencyRefundsResponse> Currencies)
{
    internal static RefundReportResponse Of(RefundReport report) => new(
        report.From,
        report.To,
        new(report.ChangesUpToUtc, TimeSpan.Zero),
        [.. report.Currencies.Select(given => new CurrencyRefundsResponse(
            given.Currency,
            Money.FromMinor(given.Refunds.Sum(row => row.TotalMinor), given.Currency),
            [.. given.Refunds.Select(RefundReasonResponse.Of)],
            Money.FromMinor(given.Discounts.Sum(row => row.AmountMinor), given.Currency),
            [.. given.Discounts.Select(row => new DiscountRowResponse(row.Kind, row.Code, row.Count, Money.FromMinor(row.AmountMinor, row.Currency)))]))]);
}

/// <summary>The refunds and discounts in one currency.</summary>
/// <param name="Currency">Its ISO 4217 code.</param>
/// <param name="Refunded">Everything given back, with tax and tips.</param>
/// <param name="Refunds">For each reason, the most first.</param>
/// <param name="Discounted">Everything taken off, without tax.</param>
/// <param name="Discounts">Each promo code, the most first, and then what staff gave.</param>
public sealed record CurrencyRefundsResponse(
    string Currency, Money Refunded, IReadOnlyList<RefundReasonResponse> Refunds, Money Discounted, IReadOnlyList<DiscountRowResponse> Discounts);

/// <summary>What was given back for one reason.</summary>
/// <param name="Reason">Why.</param>
/// <param name="Count">How many times money was given back.</param>
/// <param name="Items">For items, without tax: what the dashboard calls refunds.</param>
/// <param name="Fees">For delivery fees and surcharges, without tax.</param>
/// <param name="Tax">The tax of both.</param>
/// <param name="Tips">The tips.</param>
/// <param name="Total">All of it.</param>
public sealed record RefundReasonResponse(RefundReason Reason, int Count, Money Items, Money Fees, Money Tax, Money Tips, Money Total)
{
    internal static RefundReasonResponse Of(RefundFigures row) => new(
        row.Reason,
        row.Count,
        Money.FromMinor(row.ItemsMinor, row.Currency),
        Money.FromMinor(row.FeesMinor, row.Currency),
        Money.FromMinor(row.TaxMinor, row.Currency),
        Money.FromMinor(row.TipMinor, row.Currency),
        Money.FromMinor(row.TotalMinor, row.Currency));
}

/// <summary>What one promo code took off, or staff did.</summary>
/// <param name="Kind">A promo code, or staff.</param>
/// <param name="Code">The promo code. Null for what staff gave, whose reasons stand with the orders.</param>
/// <param name="Count">How many times it was given.</param>
/// <param name="Amount">What it took off, without tax.</param>
public sealed record DiscountRowResponse(OrderDiscountKind Kind, string? Code, int Count, Money Amount);
