using Demo.Platform.Ordering;
using Demo.Platform.Payments;

namespace Demo.Features.Reporting;

/// <summary>The sales of each trading day.</summary>
/// <param name="From">The first trading day.</param>
/// <param name="To">The last trading day.</param>
/// <param name="ChangesUpToUtc">Up to when changes are counted; <see langword="null"/> before the summaries were built for the first time.</param>
/// <param name="Currencies">The sales, apart for each currency. The restaurant's own is always there.</param>
public sealed record DayReport(DateOnly From, DateOnly To, DateTime? ChangesUpToUtc, IReadOnlyList<CurrencyDays> Currencies);

/// <param name="Total">All of the period.</param>
/// <param name="Days">Every day so far, also those without sales.</param>
public sealed record CurrencyDays(SalesFigures Total, IReadOnlyList<DayFigures> Days);

public sealed record DayFigures(DateOnly Day, SalesFigures Figures);

/// <summary>What was charged of each tax at each rate, and what of it went back.</summary>
/// <inheritdoc cref="DayReport" path="/param"/>
public sealed record TaxReport(DateOnly From, DateOnly To, DateTime? ChangesUpToUtc, IReadOnlyList<TaxFigures> Taxes);

/// <summary>What was given back and why, and what was taken off before paying.</summary>
/// <inheritdoc cref="DayReport" path="/param"/>
public sealed record RefundReport(DateOnly From, DateOnly To, DateTime ChangesUpToUtc, IReadOnlyList<CurrencyRefunds> Currencies);

/// <param name="Currency">The currency of the amounts.</param>
/// <param name="Refunds">For each reason money went back for, the most first.</param>
/// <param name="Discounts">For each promo code, the most first, and then what staff gave.</param>
public sealed record CurrencyRefunds(string Currency, IReadOnlyList<RefundFigures> Refunds, IReadOnlyList<DiscountFigures> Discounts);

/// <summary>What was given back for one reason. The items and the fees are without tax.</summary>
public sealed record RefundFigures
{
    public required string Currency { get; init; }

    public required RefundReason Reason { get; init; }

    /// <summary>Times money was given back.</summary>
    public int Count { get; init; }

    public long ItemsMinor { get; init; }

    public long FeesMinor { get; init; }

    public long TaxMinor { get; init; }

    public long TipMinor { get; init; }

    public long TotalMinor => ItemsMinor + FeesMinor + TaxMinor + TipMinor;
}

/// <summary>What one promo code took off, or staff did. Without tax.</summary>
public sealed record DiscountFigures
{
    public required string Currency { get; init; }

    public required OrderDiscountKind Kind { get; init; }

    /// <summary>The promo code; <see langword="null"/> for what staff gave.</summary>
    public string? Code { get; init; }

    /// <summary>Times it was given.</summary>
    public int Count { get; init; }

    public long AmountMinor { get; init; }
}
