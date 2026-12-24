namespace Demo.Platform.Payments;

/// <summary>Something a provider says happened to a payment. They arrive more than once and in any order.</summary>
/// <param name="Id">The event's id at the provider, the same each time it is sent.</param>
/// <param name="ProviderPaymentId">The payment's id at the provider, which leads to our own row.</param>
/// <param name="TenantId">The restaurant the provider kept with the payment: only to check our row against.</param>
/// <param name="OrderId">The order it kept with the payment, for the same check.</param>
public abstract record PaymentEvent(string Id, string ProviderPaymentId, Guid? TenantId, Guid? OrderId);

/// <summary>The customer's money was taken.</summary>
public sealed record PaymentSucceeded(string Id, string ProviderPaymentId, Guid? TenantId, Guid? OrderId, long ReceivedMinor, string Currency, DateTime AtUtc)
    : PaymentEvent(Id, ProviderPaymentId, TenantId, OrderId);

/// <summary>The provider is still working on it, as slow methods need.</summary>
public sealed record PaymentProcessing(string Id, string ProviderPaymentId, Guid? TenantId, Guid? OrderId)
    : PaymentEvent(Id, ProviderPaymentId, TenantId, OrderId);

/// <summary>A try was declined. The customer can try again on the same payment.</summary>
public sealed record PaymentDeclined(string Id, string ProviderPaymentId, Guid? TenantId, Guid? OrderId)
    : PaymentEvent(Id, ProviderPaymentId, TenantId, OrderId);

/// <summary>How the customer paid, which the provider sends apart from the success.</summary>
public sealed record PaymentMethodUsed(
    string Id, string ProviderPaymentId, Guid? TenantId, Guid? OrderId, string Method, string? CardBrand, string? CardLast4)
    : PaymentEvent(Id, ProviderPaymentId, TenantId, OrderId);

/// <summary>Where a refund of ours is.</summary>
/// <param name="Id">The event's id.</param>
/// <param name="ProviderPaymentId">The payment it comes from.</param>
/// <param name="TenantId">The restaurant the provider kept with the refund.</param>
/// <param name="OrderId">The order it kept with it.</param>
/// <param name="RefundId">Our refund row, which it kept with it too.</param>
/// <param name="ProviderRefundId">The refund's id at the provider.</param>
/// <param name="Status">Whether it is through.</param>
public sealed record PaymentRefunded(
    string Id, string ProviderPaymentId, Guid? TenantId, Guid? OrderId, Guid RefundId, string ProviderRefundId, RefundStatus Status)
    : PaymentEvent(Id, ProviderPaymentId, TenantId, OrderId);

/// <summary>Reads what a payment provider sends to our webhook address (D5.6), and refuses what it didn't send.</summary>
public interface IPaymentWebhooks
{
    /// <summary>One of <see cref="PaymentProviders"/>, as payments record it.</summary>
    string Provider { get; }

    /// <summary>The header that holds the signature.</summary>
    string SignatureHeader { get; }

    /// <summary>The event, or <see langword="null"/> for a kind nothing here needs.</summary>
    /// <exception cref="PaymentProviderException">
    /// <see cref="PaymentFailure.Refused"/> when the signature is wrong or old, and <see cref="PaymentFailure.NotSetUp"/>
    /// when our settings or the provider's don't fit together.
    /// </exception>
    PaymentEvent? Read(PaymentAccount account, string body, string? signature);
}
