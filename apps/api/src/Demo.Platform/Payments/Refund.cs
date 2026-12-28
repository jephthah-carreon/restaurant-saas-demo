using Demo.Platform.Audit;
using Demo.Platform.Data;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Identity;

namespace Demo.Platform.Payments;

/// <summary>Why money was given back (D10.4 (2)).</summary>
public enum RefundReason
{
    WrongItem,
    Quality,
    Late,
    SoldOut,
    CustomerRequest,
    Other,

    /// <summary>Never chosen by staff: the payment came too late or was replaced, so it paid for nothing and all of it goes back.</summary>
    UnusedPayment,
}

/// <summary>Where a refund is at the provider.</summary>
public enum RefundStatus
{
    /// <summary>Asked for; its amount already counts as refunded.</summary>
    Pending,

    Succeeded,
    Failed,
}

/// <summary>Money given back for an order. Amounts are in minor units of the order's currency.</summary>
public sealed class Refund : IHasStandardColumns, ITenantOwned
{
    public const int MaxNoteLength = 500;

    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    public Guid OrderId { get; init; }

    public required Guid PaymentId { get; init; }

    /// <summary>The refund's id at the provider; <see langword="null"/> until the provider has made it.</summary>
    public string? ProviderRefundId { get; set; }

    /// <summary>When the provider was first asked; <see langword="null"/> while nothing can have reached it.</summary>
    public DateTime? SentAtUtc { get; set; }

    /// <summary>When it was heard to have failed. <see cref="UpdatedAtUtc"/> can't say: erasing a customer moves it.</summary>
    public DateTime? FailedAtUtc { get; set; }

    /// <summary>Everything given back, tip and tax included.</summary>
    public required long AmountMinor { get; init; }

    public long TipMinor { get; init; }

    public long TaxMinor { get; init; }

    public RefundStatus Status { get; set; } = RefundStatus.Pending;

    public required RefundReason Reason { get; init; }

    /// <summary>Whether it gives back money that paid for the order, so the order counts it.</summary>
    public bool IsOfOrder => Reason != RefundReason.UnusedPayment;

    /// <summary>More about the reason. Free text, so it can name the customer.</summary>
    [PersonalData]
    public string? Note { get; set; }

    /// <summary>The trading day it was given back, which its reports count it on (D10.4 (5)).</summary>
    public required DateOnly BusinessDate { get; init; }

    /// <summary>The hour on the store's clock when it was given back.</summary>
    public required int LocalHour { get; init; }

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    /// <summary>Each line's part of it, charges included; empty when only a tip or an unused payment goes back.</summary>
    public List<RefundLine> Lines { get; init; } = [];
}

/// <summary>What was given back for one line, with its share of the discounts and its exact tax.</summary>
public sealed class RefundLine : ITenantOwned, IWrittenOnce
{
    public Guid TenantId { get; init; }

    public Guid OrderId { get; init; }

    public Guid RefundId { get; init; }

    public required Guid OrderLineId { get; init; }

    /// <summary>How many were given back; 0 for a part of an amount that is shared over the lines.</summary>
    public required int Quantity { get; init; }

    /// <summary>What was given back for the line, tax included.</summary>
    public required long AmountMinor { get; init; }

    public required long TaxMinor { get; init; }

    /// <summary>The part of each tax.</summary>
    public List<RefundLineTax> Taxes { get; init; } = [];
}

/// <summary>The part of one tax that was given back for a line. With all refunds together, no tax gives back more than was paid.</summary>
public sealed class RefundLineTax : ITenantOwned, IWrittenOnce
{
    public Guid TenantId { get; init; }

    public Guid OrderId { get; init; }

    public Guid RefundId { get; init; }

    public Guid OrderLineId { get; init; }

    public required Guid OrderTaxId { get; init; }

    public required long TaxMinor { get; init; }
}
