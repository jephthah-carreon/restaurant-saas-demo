using Demo.Platform.Access;
using Demo.Platform.Ordering;
using Demo.Platform.Tenancy;

namespace Demo.Platform.Reporting;

/// <summary>
/// A discount on a paid order. The discounts of an order come to what <see cref="SalesEntry"/> has for it: without tax, also
/// where the prices include it. What staff wrote for a reason isn't in it: it can name the customer.
/// </summary>
public sealed class DiscountEntry : ITenantOwned, IStoreOwned
{
    public Guid TenantId { get; private set; }

    public Guid StoreId { get; private set; }

    public DateOnly BusinessDate { get; private set; }

    public OrderDiscountKind Kind { get; private set; }

    /// <summary>The promo code; <see langword="null"/> when staff gave it.</summary>
    public string? Code { get; private set; }

    public string Currency { get; private set; } = string.Empty;

    public long AmountMinor { get; private set; }
}
