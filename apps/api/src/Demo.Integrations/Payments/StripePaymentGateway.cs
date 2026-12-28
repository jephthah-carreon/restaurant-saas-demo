using System.Net;
using Demo.Platform.Monetary;
using Demo.Platform.Payments;
using Microsoft.Extensions.Configuration;
using Stripe;

namespace Demo.Integrations.Payments;

/// <summary>
/// Payments through Stripe (D10.1). Each call reads the account's key from configuration by the name its row holds, so
/// a key is never stored, and only codes from Stripe's errors are passed on, since a message can quote what was sent.
/// </summary>
public sealed class StripePaymentGateway(IHttpClientFactory clients, IConfiguration configuration) : IPaymentGateway
{
    public const string HttpClientName = "stripe";

    /// <summary>
    /// One try's limit. With <see cref="Retries"/> more, a checkout that cancels one payment and starts another ends well
    /// within the two minutes a request can hold its idempotency key.
    /// </summary>
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    private const int Retries = 1;

    public string Provider => PaymentProviders.Stripe;

    public string? PublicKeyOf(PaymentAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);
        return KeyFor(account, $"Payments:Stripe:{account.Market}:PublishableKey", "pk");
    }

    public async Task<ProviderPayment> StartAsync(PaymentAccount account, NewPayment payment, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(payment);
        PaymentChecks.Amount(account, payment.Amount);
        var publicKey = PublicKeyOf(account);
        var options = new PaymentIntentCreateOptions
        {
            Amount = payment.Amount.Minor,
            Currency = payment.Amount.Currency.ToLowerInvariant(),
            AutomaticPaymentMethods = new() { Enabled = true },
            Metadata = new()
            {
                ["tenant_id"] = payment.TenantId.ToString(),
                ["order_id"] = payment.OrderId.ToString(),
                ["payment_id"] = payment.PaymentId.ToString(),
            },
        };
        var intent = await CallAsync(
            account, (stripe, token) => stripe.V1.PaymentIntents.CreateAsync(options, Once($"payment-{payment.PaymentId}"), token), cancellationToken);
        return Read(intent) with { PublicKey = publicKey };
    }

    public async Task<ProviderPayment> FindAsync(PaymentAccount account, string providerPaymentId, CancellationToken cancellationToken)
    {
        var publicKey = PublicKeyOf(account);
        var intent = await CallAsync(
            account, (stripe, token) => stripe.V1.PaymentIntents.GetAsync(providerPaymentId, cancellationToken: token), cancellationToken);
        return Read(intent) with { PublicKey = publicKey };
    }

    public async Task<ProviderPayment> CancelAsync(PaymentAccount account, string providerPaymentId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        // Stripe gives a key's first answer again for a day, even "still processing", so each cancel is a new call. It needs no
        // key to be safe: a payment is cancelled only once.
        var once = Once($"cancel-{Guid.NewGuid()}");
        return Read(await CallAsync(
            account,
            async (stripe, token) =>
            {
                try
                {
                    return await stripe.V1.PaymentIntents.CancelAsync(providerPaymentId, null, once, token);
                }
                catch (StripeException exception) when (exception.StripeError is { Code: "payment_intent_unexpected_state", PaymentIntent: { } intent })
                {
                    return intent;
                }
            },
            cancellationToken));
    }

    public async Task<ProviderRefund> RefundAsync(PaymentAccount account, NewRefund refund, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(refund);
        PaymentChecks.Amount(account, refund.Amount);
        var options = new RefundCreateOptions
        {
            PaymentIntent = refund.ProviderPaymentId,
            Amount = refund.Amount.Minor,
            Metadata = new()
            {
                ["tenant_id"] = refund.TenantId.ToString(),
                ["order_id"] = refund.OrderId.ToString(),
                ["refund_id"] = refund.RefundId.ToString(),
            },
        };
        var made = await CallAsync(
            account, (stripe, token) => stripe.V1.Refunds.CreateAsync(options, Once($"refund-{refund.RefundId}"), token), cancellationToken);
        return new(made.Id, StatusOf(made));
    }

    public async Task<ProviderRefund?> FindRefundAsync(PaymentAccount account, string providerPaymentId, Guid refundId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        var options = new RefundListOptions { PaymentIntent = providerPaymentId, Limit = 100 };
        return await CallAsync(
            account,
            async (stripe, token) =>
            {
                ProviderRefund? failed = null;
                await foreach (var made in stripe.V1.Refunds.ListAutoPagingAsync(options, cancellationToken: token))
                {
                    if (made.Metadata?.GetValueOrDefault("refund_id") != refundId.ToString())
                    {
                        continue;
                    }

                    if (StatusOf(made) != RefundStatus.Failed)
                    {
                        return new(made.Id, StatusOf(made));
                    }

                    // Someone may have made it again by hand after it failed.
                    failed ??= new(made.Id, RefundStatus.Failed);
                }

                return failed;
            },
            cancellationToken);
    }

    internal static RefundStatus StatusOf(Stripe.Refund refund) => refund.Status switch
    {
        "succeeded" => RefundStatus.Succeeded,
        "failed" or "canceled" => RefundStatus.Failed,
        _ => RefundStatus.Pending,
    };

    private static RequestOptions Once(string idempotencyKey) => new() { IdempotencyKey = idempotencyKey };

    private static ProviderPayment Read(PaymentIntent intent) => new(
        intent.Id,
        intent.Status switch
        {
            "processing" => PaymentState.Processing,
            "succeeded" => PaymentState.Succeeded,
            "canceled" => PaymentState.Cancelled,
            _ => PaymentState.Pending,
        },
        intent.ClientSecret)
    {
        Received = intent is { Status: "succeeded", Currency: { } currency } ? Money.FromMinor(intent.AmountReceived, currency.ToUpperInvariant()) : null,
    };

    private async Task<T> CallAsync<T>(
        PaymentAccount account, Func<StripeClient, CancellationToken, Task<T>> call, CancellationToken cancellationToken)
    {
        var stripe = ClientFor(account);
        try
        {
            return await call(stripe, cancellationToken);
        }
        catch (StripeException exception)
        {
            var status = (int)exception.HttpStatusCode;
            var reason = exception.StripeError?.Code switch
            {
                _ when status is 409 or (int)HttpStatusCode.TooManyRequests or >= 500 => PaymentFailure.Unknown,
                _ when status is (int)HttpStatusCode.Unauthorized or (int)HttpStatusCode.Forbidden => PaymentFailure.NotSetUp,
                "amount_too_small" => PaymentFailure.AmountTooSmall,
                "charge_already_refunded" => PaymentFailure.AlreadyRefunded,
                _ => PaymentFailure.Refused,
            };
            throw new PaymentProviderException(
                reason,
                $"Stripe answered {status} {exception.StripeError?.Code ?? exception.StripeError?.Type} (request {exception.StripeResponse?.RequestId}).");
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested && exception is HttpRequestException or OperationCanceledException)
        {
            throw new PaymentProviderException(PaymentFailure.Unknown, $"Stripe couldn't be reached: {exception.GetType().Name}.");
        }
    }

    private StripeClient ClientFor(PaymentAccount account)
    {
        // The library speaks one API version only, so an account pinned to another needs a matching library first.
        if (account.ApiVersion != StripeConfiguration.ApiVersion)
        {
            throw new PaymentProviderException(
                PaymentFailure.NotSetUp,
                $"The {account.Market} account is pinned to {account.ApiVersion}, and this build speaks {StripeConfiguration.ApiVersion}.");
        }

        return new StripeClient(KeyFor(account, account.SecretKeyRef, "sk", "rk"), httpClient: new SystemNetHttpClient(
            clients.CreateClient(HttpClientName), maxNetworkRetries: Retries, enableTelemetry: false));
    }

    /// <summary>A key of the right kind and mode: a live key would take real money, and a secret one must never reach a browser.</summary>
    private string KeyFor(PaymentAccount account, string setting, params ReadOnlySpan<string> kinds)
    {
        var key = configuration[setting];
        var mode = account.Mode == PaymentMode.Live ? "live" : "test";
        foreach (var kind in kinds)
        {
            if (key?.StartsWith($"{kind}_{mode}_", StringComparison.Ordinal) == true && !key.Any(char.IsWhiteSpace))
            {
                return key;
            }
        }

        throw new PaymentProviderException(
            PaymentFailure.NotSetUp, $"{setting} must hold the {account.Market} account's {mode} key, starting with {kinds[0]}_{mode}_.");
    }
}
