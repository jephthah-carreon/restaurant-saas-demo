using Demo.Platform.Access;
using Demo.Platform.Ordering;
using Demo.Platform.Tenancy;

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
public sealed class ProductDay : ITenantOwned, IStoreOwned
{
    public Guid TenantId { get; private set; }

    public Guid StoreId { get; private set; }

    public DateOnly BusinessDate { get; private set; }

    public Guid MenuItemId { get; private set; }

    public string Currency { get; private set; } = string.Empty;

    public int Quantity { get; private set; }

    public int RefundedQuantity { get; private set; }

    public long GrossMinor { get; private set; }

    public long DiscountMinor { get; private set; }

    public long RefundMinor { get; private set; }
}

/// <summary>What a store charged of a tax on a trading day, added up from its <see cref="TaxEntry"/> rows.</summary>
public sealed class TaxDay : ITenantOwned, IStoreOwned
{
    public Guid TenantId { get; private set; }

    public Guid StoreId { get; private set; }

    public DateOnly BusinessDate { get; private set; }

    public string Code { get; private set; } = string.Empty;

    /// <summary>The rate as a fraction. A tax whose rate changed has a row for each.</summary>
    public decimal Rate { get; private set; }

    /// <summary>What receipts called it.</summary>
    public string Name { get; private set; } = string.Empty;

    public string Currency { get; private set; } = string.Empty;

    public long TaxableMinor { get; private set; }

    public long TaxMinor { get; private set; }

    public long TaxableRefundMinor { get; private set; }

    public long TaxRefundMinor { get; private set; }
}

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
