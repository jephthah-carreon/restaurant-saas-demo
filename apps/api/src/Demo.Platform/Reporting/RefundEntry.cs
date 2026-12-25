using Demo.Platform.Access;
using Demo.Platform.Payments;
using Demo.Platform.Tenancy;

namespace Demo.Platform.Reporting;

/// <summary>
/// Money given back for a paid order, as <see cref="SalesEntry"/> counts it, with its reason. The note staff wrote isn't in
/// it: it can name the customer. Amounts are in minor units of <see cref="Currency"/>.
/// </summary>
public sealed class RefundEntry : ITenantOwned, IStoreOwned
{
    public Guid TenantId { get; private set; }

    public Guid StoreId { get; private set; }

    /// <summary>The trading day it was given back.</summary>
    public DateOnly BusinessDate { get; private set; }

    public RefundReason Reason { get; private set; }

    public string Currency { get; private set; } = string.Empty;

    /// <summary>For items, without tax.</summary>
    public long ItemsMinor { get; private set; }

    /// <summary>For delivery fees and surcharges, without tax.</summary>
    public long FeesMinor { get; private set; }

    public long TaxMinor { get; private set; }

    public long TipMinor { get; private set; }
}
