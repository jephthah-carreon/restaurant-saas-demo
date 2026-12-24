using Demo.Platform.Access;
using Demo.Platform.Tenancy;

namespace Demo.Platform.Reporting;

/// <summary>
/// The amounts of a store on a trading day, which every sales figure is added up from (D12.2 (1)), in minor units of
/// <see cref="Currency"/>. None holds tax but the tax ones, also where the prices include it. What was given back stands
/// apart from what was sold, since it counts on the day it was given back.
/// </summary>
public abstract class SalesAmounts : ITenantOwned, IStoreOwned
{
    public Guid TenantId { get; private set; }

    public Guid StoreId { get; private set; }

    public DateOnly BusinessDate { get; private set; }

    public string Currency { get; private set; } = string.Empty;

    /// <summary>Paid orders.</summary>
    public int Orders { get; private set; }

    /// <summary>Times money was given back.</summary>
    public int Refunds { get; private set; }

    /// <summary>The items with their choices, before discounts.</summary>
    public long GrossMinor { get; private set; }

    public long DiscountMinor { get; private set; }

    /// <summary>What was given back for items.</summary>
    public long RefundMinor { get; private set; }

    public long TaxMinor { get; private set; }

    public long TaxRefundMinor { get; private set; }

    public long TipMinor { get; private set; }

    public long TipRefundMinor { get; private set; }

    /// <summary>Delivery fees and surcharges.</summary>
    public long FeeMinor { get; private set; }

    public long FeeRefundMinor { get; private set; }
}
