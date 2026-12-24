using Demo.Platform.Access;
using Demo.Platform.Ordering;
using Demo.Platform.Tenancy;

namespace Demo.Platform.Reporting;

/// <summary>
/// A paid order, or money given back for one, as the reports count it: the order on its trading day, the refund on the day
/// it was given back. The view <c>rpt.SalesEntry</c> works it out from the orders, so it always stands for what they say now.
/// </summary>
/// <remarks>A cancelled order isn't in it, and neither is what was given back for it.</remarks>
public sealed class SalesEntry : ITenantOwned, IStoreOwned, ISalesAmounts
{
    public Guid TenantId { get; private set; }

    public Guid StoreId { get; private set; }

    public DateOnly BusinessDate { get; private set; }

    /// <summary>The hour on the store's clock.</summary>
    public int LocalHour { get; private set; }

    public Guid OrderId { get; private set; }

    public OrderSource Source { get; private set; }

    public OrderType Type { get; private set; }

    public string Currency { get; private set; } = string.Empty;

    /// <summary>1 for an order, 0 for a refund.</summary>
    public int Orders { get; private set; }

    /// <summary>1 for a refund, 0 for an order.</summary>
    public int Refunds { get; private set; }

    public long GrossMinor { get; private set; }

    public long DiscountMinor { get; private set; }

    public long RefundMinor { get; private set; }

    public long TaxMinor { get; private set; }

    public long TaxRefundMinor { get; private set; }

    public long TipMinor { get; private set; }

    public long TipRefundMinor { get; private set; }

    public long FeeMinor { get; private set; }

    public long FeeRefundMinor { get; private set; }
}
