using Demo.Platform.Tenancy;

namespace Demo.Platform.Ordering;

/// <summary>Where a discount comes from (D1.10).</summary>
public enum OrderDiscountKind
{
    PromoCode,

    /// <summary>Given by a staff member, for a reason.</summary>
    Comp,
}

/// <summary>A discount on an order. Each line holds its share of it.</summary>
public sealed class OrderDiscount : ITenantOwned
{
    public const int MaxCodeLength = 40;

    public const int MaxReasonLength = 200;

    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    public Guid OrderId { get; init; }

    public required OrderDiscountKind Kind { get; init; }

    /// <summary>The promo code as it was when the order was placed.</summary>
    public string? Code { get; init; }

    public Guid? PromoCodeId { get; init; }

    /// <summary>Why a staff member gave it.</summary>
    public string? Reason { get; init; }

    /// <summary>The amount off, in minor units of the order's currency.</summary>
    public required long AmountMinor { get; init; }

    /// <summary>The staff member who gave it; <see langword="null"/> for a promo code, and when platform support did, as the audit log says.</summary>
    public Guid? MembershipId { get; init; }

    public required DateTime CreatedAtUtc { get; init; }
}
