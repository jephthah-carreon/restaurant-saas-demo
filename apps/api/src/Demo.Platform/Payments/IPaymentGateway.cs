using Demo.Platform.Monetary;

namespace Demo.Platform.Payments;

/// <summary>The providers a payment can name.</summary>
public static class PaymentProviders
{
    public const string Stripe = "stripe";

    /// <summary>Takes no real money and calls nobody.</summary>
    public const string Test = "test";
}

/// <summary>A payment to start at the provider.</summary>
/// <param name="PaymentId">Our payment row. The same id always gives the same payment at the provider.</param>
/// <param name="OrderId">The order it pays, which the provider keeps with it.</param>
/// <param name="TenantId">The restaurant, which the provider keeps with it.</param>
/// <param name="Amount">What to take.</param>
public sealed record NewPayment(Guid PaymentId, Guid OrderId, Guid TenantId, Money Amount);

/// <summary>A payment as the provider has it.</summary>
/// <param name="ProviderPaymentId">Its id at the provider.</param>
/// <param name="State">Where it is.</param>
/// <param name="ClientSecret">What the customer's own browser needs to finish paying. Never stored or logged.</param>
/// <param name="PublicKey">The account's public key, for the provider's script in the browser.</param>
public sealed record ProviderPayment(string ProviderPaymentId, PaymentState State, string? ClientSecret = null, string? PublicKey = null)
{
    /// <summary>What came in, once it succeeded.</summary>
    public Money? Received { get; init; }

    /// <summary>Leaves the client secret out, since a record prints every value it holds.</summary>
    public override string ToString() => $"{ProviderPaymentId} ({State})";
}

/// <summary>Money to give back.</summary>
/// <param name="RefundId">Our refund row. The same id gives the same refund at the provider, for 24 hours.</param>
/// <param name="OrderId">The order, which the provider keeps with it.</param>
/// <param name="TenantId">The restaurant, which the provider keeps with it.</param>
/// <param name="ProviderPaymentId">The payment it comes from.</param>
/// <param name="Amount">How much to give back.</param>
public sealed record NewRefund(Guid RefundId, Guid OrderId, Guid TenantId, string ProviderPaymentId, Money Amount);

/// <summary>A refund as the provider has it.</summary>
/// <param name="ProviderRefundId">Its id at the provider.</param>
/// <param name="Status">Whether it is through.</param>
public sealed record ProviderRefund(string ProviderRefundId, RefundStatus Status);

/// <summary>
/// Takes and returns money through a payment provider (D22.2). Each call names the account it runs on, since every market
/// has its own. A call with the same id can be repeated for 24 hours and does its work once; after that, look at the provider
/// first. A capture, cancel or refund
/// that has begun must finish, so pass the host's stopping token to those and never a request's.
/// </summary>
/// <exception cref="PaymentProviderException">The provider refused the call or couldn't be reached.</exception>
public interface IPaymentGateway
{
    /// <summary>One of <see cref="PaymentProviders"/>, as payments record it.</summary>
    string Provider { get; }

    /// <summary>The account's key for the provider's script in a browser; <see langword="null"/> when it needs none.</summary>
    string? PublicKeyOf(PaymentAccount account);

    Task<ProviderPayment> StartAsync(PaymentAccount account, NewPayment payment, CancellationToken cancellationToken);

    /// <summary>Where a payment is now, with what the customer's browser needs to finish it.</summary>
    Task<ProviderPayment> FindAsync(PaymentAccount account, string providerPaymentId, CancellationToken cancellationToken);

    /// <summary>
    /// Stops a payment nobody has finished. When the customer paid first, nothing is stopped and the answer says where the
    /// payment is.
    /// </summary>
    Task<ProviderPayment> CancelAsync(PaymentAccount account, string providerPaymentId, CancellationToken cancellationToken);

    Task<ProviderRefund> RefundAsync(PaymentAccount account, NewRefund refund, CancellationToken cancellationToken);

    /// <summary>
    /// The refund the provider made for our refund row; <see langword="null"/> when it has none. That isn't a refusal: one that
    /// was asked for a moment ago can still appear.
    /// </summary>
    Task<ProviderRefund?> FindRefundAsync(PaymentAccount account, string providerPaymentId, Guid refundId, CancellationToken cancellationToken);
}
