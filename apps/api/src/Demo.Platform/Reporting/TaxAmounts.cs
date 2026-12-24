using Demo.Platform.Access;
using Demo.Platform.Tenancy;

namespace Demo.Platform.Reporting;

/// <summary>What a store charged of a tax on a trading day, in minor units of <see cref="Currency"/>.</summary>
public abstract class TaxAmounts : ITenantOwned, IStoreOwned
{
    public Guid TenantId { get; private set; }

    public Guid StoreId { get; private set; }

    public DateOnly BusinessDate { get; private set; }

    /// <summary>Which tax it is.</summary>
    public string Code { get; private set; } = string.Empty;

    /// <summary>What receipts called it.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>The rate as a fraction. A tax whose rate changed has a row for each.</summary>
    public decimal Rate { get; private set; }

    public string Currency { get; private set; } = string.Empty;

    /// <summary>What it was charged on, without any tax.</summary>
    public long TaxableMinor { get; private set; }

    public long TaxMinor { get; private set; }

    /// <summary>The part of <see cref="TaxableMinor"/> that was given back.</summary>
    public long TaxableRefundMinor { get; private set; }

    public long TaxRefundMinor { get; private set; }
}
