using Demo.Platform.Audit;
using Demo.Platform.Tenancy;

namespace Demo.Platform.Ordering;

/// <summary>One tax on an order, at the rate of its day. Amounts are in minor units of the order's currency.</summary>
public sealed class OrderTax : ITenantOwned, IWrittenOnce
{
    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    public Guid OrderId { get; init; }

    /// <summary>Which tax it is, from the store's rates.</summary>
    public required string Code { get; init; }

    /// <summary>What receipts call it.</summary>
    public required string Name { get; init; }

    /// <summary>The rate as a fraction.</summary>
    public required decimal Rate { get; init; }

    /// <summary>The amounts it applied to, added up.</summary>
    public required long TaxableMinor { get; init; }

    /// <summary>The tax, rounded once for the whole order.</summary>
    public required long TaxMinor { get; init; }

    public required int SortOrder { get; init; }
}

/// <summary>A line's share of one of the order's taxes. The shares of all lines add up to it.</summary>
public sealed class OrderLineTax : ITenantOwned, IWrittenOnce
{
    public Guid TenantId { get; init; }

    public Guid OrderId { get; init; }

    public Guid OrderLineId { get; init; }

    public Guid OrderTaxId { get; init; }

    /// <summary>The tax; a query must include it.</summary>
    public required OrderTax OrderTax { get; init; }

    public required long TaxableMinor { get; init; }

    public required long TaxMinor { get; init; }
}
