namespace Demo.Platform.Reporting;

/// <summary>
/// The amounts every sales figure is added up from (D12.2 (1)), in minor units of <see cref="Currency"/>. None holds tax but
/// the tax ones, also where the prices include it. What was given back stands apart from what was sold, since it counts on
/// the day it was given back.
/// </summary>
public interface ISalesAmounts
{
    string Currency { get; }

    /// <summary>Paid orders.</summary>
    int Orders { get; }

    /// <summary>Times money was given back.</summary>
    int Refunds { get; }

    /// <summary>The items with their choices, before discounts.</summary>
    long GrossMinor { get; }

    long DiscountMinor { get; }

    /// <summary>What was given back for items.</summary>
    long RefundMinor { get; }

    long TaxMinor { get; }

    long TaxRefundMinor { get; }

    long TipMinor { get; }

    long TipRefundMinor { get; }

    /// <summary>Delivery fees and surcharges.</summary>
    long FeeMinor { get; }

    long FeeRefundMinor { get; }
}
