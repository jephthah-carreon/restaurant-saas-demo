using Demo.Platform.Access;
using Demo.Platform.Tenancy;

namespace Demo.Platform.Reporting;

/// <summary>What a store sold of an item on a trading day. Amounts are without tax, in minor units of <see cref="Currency"/>.</summary>
public abstract class ProductAmounts : ITenantOwned, IStoreOwned
{
    public Guid TenantId { get; private set; }

    public Guid StoreId { get; private set; }

    public DateOnly BusinessDate { get; private set; }

    public Guid MenuItemId { get; private set; }

    /// <summary>What the customer bought: the combo that the item came in, or the item itself.</summary>
    public Guid SoldAsId { get; private set; }

    public string Currency { get; private set; } = string.Empty;

    public int Quantity { get; private set; }

    /// <summary>How many were given back; 0 for a part of an amount.</summary>
    public int RefundedQuantity { get; private set; }

    public long GrossMinor { get; private set; }

    public long DiscountMinor { get; private set; }

    public long RefundMinor { get; private set; }
}
