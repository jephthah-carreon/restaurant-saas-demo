using Demo.Platform.Access;
using Demo.Platform.Tenancy;

namespace Demo.Platform.Reporting;

/// <summary>An item sold on a paid order, or given back, as <see cref="SalesEntry"/> counts them. Amounts are without tax.</summary>
public sealed class ProductEntry : ITenantOwned, IStoreOwned
{
    public Guid TenantId { get; private set; }

    public Guid StoreId { get; private set; }

    public DateOnly BusinessDate { get; private set; }

    public Guid OrderId { get; private set; }

    public Guid MenuItemId { get; private set; }

    public string Currency { get; private set; } = string.Empty;

    public int Quantity { get; private set; }

    /// <summary>How many were given back; 0 for a part of an amount.</summary>
    public int RefundedQuantity { get; private set; }

    public long GrossMinor { get; private set; }

    public long DiscountMinor { get; private set; }

    public long RefundMinor { get; private set; }
}
