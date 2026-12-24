using Demo.Platform.Ordering;

namespace Demo.Platform.Reporting;

/// <summary>
/// A paid order, or money given back for one, as the reports count it: the order on its trading day, the refund on the day
/// it was given back. The view <c>rpt.SalesEntry</c> works it out from the orders, so it always stands for what they say now.
/// </summary>
/// <remarks>A cancelled order isn't in it, and neither is what was given back for it.</remarks>
public sealed class SalesEntry : SalesAmounts
{
    /// <summary>The hour on the store's clock.</summary>
    public int LocalHour { get; private set; }

    public Guid OrderId { get; private set; }

    public OrderSource Source { get; private set; }

    public OrderType Type { get; private set; }
}
