using Demo.Platform.Ordering;

namespace Demo.Platform.Reporting;

/// <summary>
/// A store's sales on a trading day from one source and of one type, added up from its <see cref="SalesEntry"/> rows
/// (D12.1 (3)). Like the other summaries it is only ever built again from the orders, never changed.
/// </summary>
public sealed class SalesDay : SalesAmounts
{
    public OrderSource Source { get; private set; }

    public OrderType Type { get; private set; }
}

/// <summary>A store's sales in one hour of a trading day.</summary>
public sealed class SalesHour : SalesAmounts
{
    /// <summary>The hour on the store's clock.</summary>
    public int LocalHour { get; private set; }
}

/// <summary>What a store sold of an item on a trading day, added up from its <see cref="ProductEntry"/> rows.</summary>
public sealed class ProductDay : ProductAmounts;

/// <summary>What a store charged of a tax on a trading day, added up from its <see cref="TaxEntry"/> rows.</summary>
public sealed class TaxDay : TaxAmounts;

/// <summary>How far the summaries are: one row for all restaurants, once the first run is done.</summary>
public sealed class SummaryProgress
{
    public const int OnlyId = 1;

    public int Id { get; init; } = OnlyId;

    /// <summary>Every change to an order or refund with a row version below this one is in the summaries.</summary>
    public required byte[] Watermark { get; set; }

    /// <summary>
    /// When the last complete run started. What was saved by then is in the summaries, but for the few changes that were made
    /// while another was still being saved: those come with the next run.
    /// </summary>
    public required DateTime RefreshedAtUtc { get; set; }
}
