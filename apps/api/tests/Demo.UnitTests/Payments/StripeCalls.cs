using System.Net;
using System.Text;
using Demo.Integrations.Payments;
using Demo.Platform.Payments;
using Demo.Platform.Tenancy;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting.Internal;

namespace Demo.UnitTests.Payments;

/// <summary>One call the adapter made to Stripe.</summary>
internal sealed record StripeCall(HttpMethod Method, string Path, string Body, string? Key, string? IdempotencyKey, string? Version, string Query = "");

/// <summary>Stands in for Stripe's servers: answers as they do, and does repeated calls once by their idempotency key.</summary>
internal sealed class StripeCalls : HttpMessageHandler
{
    public const string UsKey = "sk_test_us";

    private readonly Dictionary<string, (HttpStatusCode Status, string Json)> _answers = [];

    public List<StripeCall> Calls { get; } = [];

    /// <summary>What to answer instead, such as a decline or an outage.</summary>
    public Func<StripeCall, HttpResponseMessage>? Answer { get; set; }

    public static PaymentAccount Account(Market market = Market.US, PaymentMode mode = PaymentMode.Test, string version = "2026-11-18.endive") => new()
    {
        Market = market,
        Provider = "Stripe",
        ProviderAccountId = "acct_demo",
        Mode = mode,
        Currency = market == Market.US ? "USD" : "AUD",
        ApiVersion = version,
        SecretKeyRef = $"Payments:Stripe:{market}:SecretKey",
        WebhookSecretRef = $"Payments:Stripe:{market}:WebhookSecret",
    };

    public static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    public IPaymentGateway Gateway(string? usKey = UsKey, string? usPublicKey = "pk_test_us")
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
        [
            new("Payments:Stripe:US:SecretKey", usKey), new("Payments:Stripe:US:PublishableKey", usPublicKey),
            new("Payments:Stripe:AU:SecretKey", "sk_test_au"), new("Payments:Stripe:AU:PublishableKey", "pk_test_au"),
        ]).Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddPaymentGateway(configuration, new HostingEnvironment { EnvironmentName = "Production" });
        services.ConfigureHttpClientDefaults(client => client.ConfigurePrimaryHttpMessageHandler(() => this));
        return services.BuildServiceProvider().GetRequiredService<IPaymentGateway>();
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var call = new StripeCall(
            request.Method,
            request.RequestUri!.AbsolutePath,
            request.Content is null ? "" : WebUtility.UrlDecode(await request.Content.ReadAsStringAsync(cancellationToken)),
            request.Headers.Authorization?.Parameter,
            Header(request, "Idempotency-Key"),
            Header(request, "Stripe-Version"),
            request.RequestUri.Query);
        Calls.Add(call);
        var id = Guid.NewGuid().ToString("N")[..24];
        var json = call.Path switch
        {
            "/v1/payment_intents" => $$"""{"id":"pi_{{id}}","object":"payment_intent","status":"requires_payment_method","client_secret":"pi_{{id}}_secret_x"}""",
            "/v1/refunds" => $$"""{"id":"re_{{id}}","object":"refund","status":"succeeded"}""",
            var path when call.Method == HttpMethod.Get => $$"""{"id":"{{path.Split('/')[3]}}","object":"payment_intent","status":"requires_payment_method","client_secret":"{{path.Split('/')[3]}}_secret_x"}""",
            _ => $$"""{"id":"{{call.Path.Split('/')[3]}}","object":"payment_intent","status":"canceled"}""",
        };
        using var answer = Answer?.Invoke(call) ?? Json(HttpStatusCode.OK, json);
        var fresh = (answer.StatusCode, await answer.Content.ReadAsStringAsync(cancellationToken));
        if (call.IdempotencyKey is { } key && answer.StatusCode is not (HttpStatusCode.Conflict or HttpStatusCode.TooManyRequests))
        {
            // Stripe gives a key's first answer again, errors too.
            _answers.TryAdd(key, fresh);
            fresh = _answers[key];
        }

        return Json(fresh.Item1, fresh.Item2);
    }

    private static string? Header(HttpRequestMessage request, string name) =>
        request.Headers.TryGetValues(name, out var values) ? values.Single() : null;
}
