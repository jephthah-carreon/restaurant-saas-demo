using Demo.Platform.Data;
using Demo.Platform.Tenancy;

namespace Demo.Platform.Payments;

/// <summary>Where a payment is at the provider.</summary>
public enum PaymentState
{
    /// <summary>The customer hasn't finished paying, or can try again after a decline.</summary>
    Pending,

    /// <summary>The provider is still working on it, as slow methods need.</summary>
    Processing,

    Succeeded,
    Cancelled,

    /// <summary>
    /// Paid, but not the amount or currency the order asks. The order waits for staff and never reaches the kitchen.
    /// </summary>
    Mismatched,

    /// <summary>Paid when the order had ended or asked another amount. It paid for nothing, and all of it goes back by itself.</summary>
    Unused,
}

/// <summary>Money taken for an order. Card numbers never come here: only the brand and the last four digits.</summary>
public sealed class Payment : IHasStandardColumns, ITenantOwned
{
    public const int MaxProviderLength = 32;

    public const int MaxProviderPaymentIdLength = 200;

    public const int MaxMethodLength = 32;

    public const int Last4Length = 4;

    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    public Guid OrderId { get; init; }

    /// <summary>Who takes the payment, such as <c>stripe</c>.</summary>
    public required string Provider { get; init; }

    /// <summary>The payment's id at the provider; <see langword="null"/> until the provider has made it.</summary>
    public string? ProviderPaymentId { get; set; }

    /// <summary>The amount in minor units of the order's currency.</summary>
    public required long AmountMinor { get; init; }

    public PaymentState Status { get; set; } = PaymentState.Pending;

    /// <summary>How it was paid, such as <c>card</c>.</summary>
    public string? Method { get; set; }

    public string? CardBrand { get; set; }

    public string? CardLast4 { get; set; }

    public DateTime? PaidAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];
}
