using Demo.Platform.Audit;
using Demo.Platform.Tenancy;

namespace Demo.Platform.Ordering;

/// <summary>What a line of an order is for. Charges are lines too, so one way of taxing covers everything (D9.4 (2)).</summary>
public enum OrderLineKind
{
    Item,

    /// <summary>A set sold at one price; its parts are lines of their own.</summary>
    Combo,

    /// <summary>One item of a combo.</summary>
    ComboPart,

    DeliveryFee,

    /// <summary>A charge for a day or a public holiday.</summary>
    Surcharge,
}

/// <summary>One line of an order, as it was sold. Amounts are in minor units of the order's currency.</summary>
public sealed class OrderLine : ITenantOwned, IWrittenOnce
{
    public const int MaxNameLength = 200;

    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    public Guid OrderId { get; init; }

    public required OrderLineKind Kind { get; init; }

    /// <summary>The combo a <see cref="OrderLineKind.ComboPart"/> belongs to.</summary>
    public Guid? ParentLineId { get; init; }

    /// <summary>The item sold; <see langword="null"/> for a charge.</summary>
    public Guid? MenuItemId { get; init; }

    public required string Name { get; init; }

    public required int Quantity { get; init; }

    /// <summary>The price of one, with its choices.</summary>
    public required long UnitPriceMinor { get; set; }

    public required long TotalMinor { get; set; }

    /// <summary>The line's share of the order's discounts, taken off before tax (D1.10).</summary>
    public long DiscountMinor { get; set; }

    /// <summary>The percent of the items a <see cref="OrderLineKind.Surcharge"/> is; <see langword="null"/> on other lines and on older orders.</summary>
    public decimal? SurchargePercent { get; init; }

    public required int SortOrder { get; init; }

    public List<OrderLineOption> Options { get; init; } = [];

    /// <summary>The line's share of each tax that applies to it.</summary>
    public List<OrderLineTax> Taxes { get; init; } = [];
}

/// <summary>A choice made for a line, as it was sold.</summary>
public sealed class OrderLineOption : ITenantOwned, IWrittenOnce
{
    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    public Guid OrderLineId { get; init; }

    public required Guid ModifierOptionId { get; init; }

    public required string Name { get; init; }

    /// <summary>What it added to one; already in the line's unit price.</summary>
    public required long PriceMinor { get; init; }

    public required int SortOrder { get; init; }
}
