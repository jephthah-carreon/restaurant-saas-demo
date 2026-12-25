using Demo.Platform.Ordering;

namespace Demo.Features.Reporting;

/// <summary>What the dashboard shows for a period and stores.</summary>
/// <param name="From">The first trading day.</param>
/// <param name="To">The last trading day.</param>
/// <param name="Stores">The stores it is about.</param>
/// <param name="Step">How long a step of the trend is.</param>
/// <param name="ChangesUpToUtc">Up to when changes are counted; <see langword="null"/> before the summaries were built for the first time.</param>
/// <param name="Currencies">The sales, apart for each currency. The restaurant's own is always there.</param>
public sealed record Dashboard(
    DateOnly From, DateOnly To, IReadOnlyList<ReportStore> Stores, TrendStep Step, DateTime? ChangesUpToUtc, IReadOnlyList<CurrencySales> Currencies);

/// <summary>The sales in one currency.</summary>
/// <param name="Figures">All of the period.</param>
/// <param name="Before">The days it is compared with, when that was asked for and the summaries have them.</param>
/// <param name="Trend">Every step of the period so far, also those without sales.</param>
/// <param name="Sources">For each source that sold something.</param>
/// <param name="Types">For each order type that was sold.</param>
/// <param name="Stores">For each store, also those without sales.</param>
/// <param name="Hours">For each hour of a weekday with sales.</param>
/// <param name="Taxes">For each tax.</param>
public sealed record CurrencySales(
    SalesFigures Figures,
    SalesFigures? Before,
    IReadOnlyList<TrendPoint> Trend,
    IReadOnlyList<SalesGroup<OrderSource>> Sources,
    IReadOnlyList<SalesGroup<OrderType>> Types,
    IReadOnlyList<SalesGroup<Guid>> Stores,
    IReadOnlyList<SalesGroup<WeekdayHour>> Hours,
    IReadOnlyList<TaxFigures> Taxes);

/// <summary>One step of the trend.</summary>
/// <param name="Start">Its first trading day.</param>
/// <param name="Hour">The hour on the store's clock, when the steps are hours.</param>
/// <param name="IsPartial">The step isn't over yet, or the period has only a part of it.</param>
/// <param name="Figures">The sales.</param>
public sealed record TrendPoint(DateOnly Start, int? Hour, bool IsPartial, SalesFigures Figures);

/// <summary>An hour on the store's clock, on the trading days of a weekday.</summary>
public readonly record struct WeekdayHour(DayOfWeek Weekday, int Hour);

/// <summary>What was charged of one tax at one rate.</summary>
public sealed record TaxFigures
{
    public required string Currency { get; init; }

    public required string Code { get; init; }

    /// <summary>What receipts call it.</summary>
    public required string Name { get; init; }

    /// <summary>The rate as a fraction.</summary>
    public required decimal Rate { get; init; }

    /// <summary>What it was charged on, without tax.</summary>
    public long TaxableMinor { get; init; }

    public long TaxMinor { get; init; }

    public long TaxableRefundMinor { get; init; }

    public long TaxRefundMinor { get; init; }
}

/// <summary>What was sold of an item. Amounts are without tax.</summary>
public sealed record ProductFigures
{
    public required string Currency { get; init; }

    public required Guid MenuItemId { get; init; }

    public string Name { get; init; } = "";

    public int Quantity { get; init; }

    public int RefundedQuantity { get; init; }

    public long GrossMinor { get; init; }

    public long DiscountMinor { get; init; }

    public long RefundMinor { get; init; }

    public long NetMinor => GrossMinor - DiscountMinor - RefundMinor;
}

/// <summary>What the products of a report are sorted by, the most first.</summary>
public enum ProductOrder
{
    NetSales,

    /// <summary>How many were sold and not given back.</summary>
    Quantity,
}

/// <summary>How the products of a report count a combo. The money comes to the same either way (D12.2 (6)).</summary>
public enum ComboCounting
{
    /// <summary>As the items in it. The combo has a row only for money of its own, such as a choice that costs more.</summary>
    Parts,

    /// <summary>As one product, with all of its money.</summary>
    Whole,
}

/// <summary>The products of a report.</summary>
/// <inheritdoc cref="Dashboard" path="/param"/>
public sealed record ProductSales(DateOnly From, DateOnly To, DateTime? ChangesUpToUtc, IReadOnlyList<ProductFigures> Products);
