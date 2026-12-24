using Demo.Platform.Payments;
using Demo.Platform.Tenancy;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Stripe;

namespace Demo.Integrations.Payments;

/// <summary>Reads Stripe's webhooks with the signing secret of the account they are for (D5.6).</summary>
public sealed partial class StripePaymentWebhooks(IConfiguration configuration, TimeProvider time, ILogger<StripePaymentWebhooks> logger) : IPaymentWebhooks
{
    /// <summary>How old a signature may be, so a copied request can't be sent again later.</summary>
    internal const int ToleranceSeconds = 300;

    public string Provider => PaymentProviders.Stripe;

    public string SignatureHeader => "Stripe-Signature";

    public PaymentEvent? Read(PaymentAccount account, string body, string? signature)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(body);
        var secret = configuration[account.WebhookSecretRef];
        if (secret?.StartsWith("whsec_", StringComparison.Ordinal) != true)
        {
            throw new PaymentProviderException(
                PaymentFailure.NotSetUp, $"{account.WebhookSecretRef} must hold the {account.Market} account's webhook signing secret, starting with whsec_.");
        }

        try
        {
            EventUtility.ValidateSignature(body, signature ?? "", secret, ToleranceSeconds, time.GetUtcNow().ToUnixTimeSeconds());
        }
        catch (StripeException)
        {
            throw new PaymentProviderException(PaymentFailure.Refused, "The signature is missing, wrong or old.");
        }

        var sent = EventUtility.ParseEvent(body, throwOnApiVersionMismatch: false);
        if (sent.Livemode != (account.Mode == PaymentMode.Live))
        {
            throw new PaymentProviderException(
                PaymentFailure.NotSetUp, $"The {account.Market} webhook sends events with live mode {sent.Livemode} to an account in {account.Mode} mode.");
        }

        if (sent.ApiVersion != account.ApiVersion)
        {
            // Read all the same: neither the event nor its webhook can ever change version, and the money is already taken.
            LogOtherVersion(logger, account.Market, sent.ApiVersion, account.ApiVersion);
        }

        return sent.Data.Object switch
        {
            PaymentIntent intent => Read(sent, intent),
            Charge { PaymentIntentId: { } id, PaymentMethodDetails: { } details } charge when sent.Type == EventTypes.ChargeSucceeded =>
                new PaymentMethodUsed(
                    sent.Id, id, IdIn(charge.Metadata, "tenant_id"), IdIn(charge.Metadata, "order_id"), details.Type, details.Card?.Brand, details.Card?.Last4),
            Stripe.Refund refund when sent.Type is EventTypes.RefundCreated or EventTypes.RefundUpdated or EventTypes.RefundFailed =>
                Read(sent, refund, account.Market),
            _ => null,
        };
    }

    private PaymentRefunded? Read(Event sent, Stripe.Refund refund, Market market)
    {
        if (IdIn(refund.Metadata, "refund_id") is { } id && refund.PaymentIntentId is { } payment)
        {
            return new(
                sent.Id, payment, IdIn(refund.Metadata, "tenant_id"), IdIn(refund.Metadata, "order_id"), id, refund.Id, StripePaymentGateway.StatusOf(refund));
        }

        LogForeignRefund(logger, refund.Id, market);
        return null;
    }

    private static PaymentEvent? Read(Event sent, PaymentIntent intent)
    {
        var (tenant, order) = (IdIn(intent.Metadata, "tenant_id"), IdIn(intent.Metadata, "order_id"));
        return sent.Type switch
        {
            EventTypes.PaymentIntentSucceeded when intent.Currency is null => throw new PaymentProviderException(
                PaymentFailure.NotSetUp, $"The success {sent.Id} says no currency; it was made for {sent.ApiVersion}."),
            EventTypes.PaymentIntentSucceeded => new PaymentSucceeded(
                sent.Id, intent.Id, tenant, order, intent.AmountReceived, intent.Currency.ToUpperInvariant(), sent.Created),
            EventTypes.PaymentIntentProcessing => new PaymentProcessing(sent.Id, intent.Id, tenant, order),
            EventTypes.PaymentIntentPaymentFailed => new PaymentDeclined(sent.Id, intent.Id, tenant, order),
            _ => null,
        };
    }

    private static Guid? IdIn(Dictionary<string, string>? metadata, string name) =>
        Guid.TryParse(metadata?.GetValueOrDefault(name), out var id) ? id : null;

    [LoggerMessage(LogLevel.Warning, "Refund {ProviderRefundId} on the {Market} account wasn't made here, so its order doesn't show it")]
    private static partial void LogForeignRefund(ILogger logger, string providerRefundId, Market market);

    [LoggerMessage(LogLevel.Warning, "The {Market} webhook sends {Version} events and the account is pinned to {Pinned}: make a new webhook on that version")]
    private static partial void LogOtherVersion(ILogger logger, Market market, string? version, string pinned);
}
