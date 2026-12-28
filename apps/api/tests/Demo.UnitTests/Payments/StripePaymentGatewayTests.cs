using System.Net;
using Demo.Platform.Monetary;
using Demo.Platform.Payments;
using Demo.Platform.Tenancy;

namespace Demo.UnitTests.Payments;

/// <summary>What the adapter sends to Stripe, and how it reads the answers.</summary>
public sealed class StripePaymentGatewayTests : PaymentGatewayContractTests, IDisposable
{
    private readonly StripeCalls _stripe = new();
    private readonly IPaymentGateway _gateway;

    public StripePaymentGatewayTests() => _gateway = _stripe.Gateway();

    protected override IPaymentGateway Gateway => _gateway;

    public void Dispose() => _stripe.Dispose();

    [Fact]
    public async Task A_payment_names_the_amount_and_the_order_and_nobodys_details()
    {
        var started = await _gateway.StartAsync(StripeCalls.Account(), Payment, Ct);

        var call = _stripe.Calls.ShouldHaveSingleItem();
        call.Body.Split('&').ShouldBe(
            [
                "amount=4331", "currency=usd", "automatic_payment_methods[enabled]=true",
                $"metadata[tenant_id]={Payment.TenantId}", $"metadata[order_id]={Payment.OrderId}", $"metadata[payment_id]={Payment.PaymentId}",
            ],
            ignoreOrder: true);
        started.PublicKey.ShouldBe("pk_test_us");
    }

    [Fact]
    public async Task Every_call_is_pinned_to_the_accounts_version_and_carries_an_idempotency_key()
    {
        await _gateway.StartAsync(StripeCalls.Account(), Payment, Ct);
        await _gateway.CancelAsync(StripeCalls.Account(), "pi_1", Ct);
        var refund = new NewRefund(Guid.NewGuid(), Payment.OrderId, Payment.TenantId, "pi_1", new Money(5m, "USD"));
        await _gateway.RefundAsync(StripeCalls.Account(), refund, Ct);

        _stripe.Calls.Count.ShouldBe(3);
        _stripe.Calls.ShouldAllBe(call => call.Version == "2026-11-18.endive" && !string.IsNullOrEmpty(call.IdempotencyKey));
        _stripe.Calls.Select(call => call.IdempotencyKey).ShouldBeUnique();
        _stripe.Calls[2].Body.Split('&').ShouldBe(
            [
                "payment_intent=pi_1", "amount=500",
                $"metadata[tenant_id]={Payment.TenantId}", $"metadata[order_id]={Payment.OrderId}", $"metadata[refund_id]={refund.RefundId}",
            ],
            ignoreOrder: true);
    }

    [Theory]
    [InlineData(Market.US, "sk_test_us")]
    [InlineData(Market.AU, "sk_test_au")]
    public async Task Each_market_uses_its_own_accounts_key(Market market, string key)
    {
        var account = StripeCalls.Account(market);

        await _gateway.StartAsync(account, Payment with { Amount = new Money(12.5m, account.Currency) }, Ct);

        _stripe.Calls.ShouldHaveSingleItem().Key.ShouldBe(key);
    }

    [Theory]
    [InlineData("requires_payment_method", PaymentState.Pending)]
    [InlineData("requires_confirmation", PaymentState.Pending)]
    [InlineData("requires_action", PaymentState.Pending)]
    [InlineData("processing", PaymentState.Processing)]
    [InlineData("succeeded", PaymentState.Succeeded)]
    [InlineData("canceled", PaymentState.Cancelled)]
    public async Task Each_status_has_one_meaning_here(string status, PaymentState state)
    {
        _stripe.Answer = _ => StripeCalls.Json(HttpStatusCode.OK, $$"""{"id":"pi_1","object":"payment_intent","status":"{{status}}"}""");

        (await _gateway.StartAsync(StripeCalls.Account(), Payment, Ct)).State.ShouldBe(state);
    }

    [Theory]
    [InlineData("pending", RefundStatus.Pending)]
    [InlineData("requires_action", RefundStatus.Pending)]
    [InlineData("succeeded", RefundStatus.Succeeded)]
    [InlineData("failed", RefundStatus.Failed)]
    [InlineData("canceled", RefundStatus.Failed)]
    public async Task Each_refund_status_has_one_meaning_here(string status, RefundStatus expected)
    {
        _stripe.Answer = _ => StripeCalls.Json(HttpStatusCode.OK, $$"""{"id":"re_1","object":"refund","status":"{{status}}"}""");

        (await _gateway.RefundAsync(StripeCalls.Account(), new(Guid.NewGuid(), Payment.OrderId, Payment.TenantId, "pi_1", new Money(5m, "USD")), Ct)).Status.ShouldBe(expected);
    }

    [Theory]
    [InlineData("failed", "succeeded", "re_3", RefundStatus.Succeeded)]
    [InlineData("failed", "failed", "re_2", RefundStatus.Failed)]
    [InlineData("pending", "succeeded", "re_2", RefundStatus.Pending)]
    public async Task A_refund_of_ours_is_found_on_any_page(string second, string third, string found, RefundStatus status)
    {
        var ours = Guid.NewGuid();
        _stripe.Answer = call => StripeCalls.Json(HttpStatusCode.OK, call.Query.Contains("starting_after=re_2", StringComparison.Ordinal)
            ? $$$"""{"object":"list","has_more":false,"data":[{"id":"re_3","object":"refund","status":"{{{third}}}","metadata":{"refund_id":"{{{ours}}}"}}]}"""
            : $$$"""{"object":"list","has_more":true,"data":[{"id":"re_1","object":"refund","status":"succeeded","metadata":{}},{"id":"re_2","object":"refund","status":"{{{second}}}","metadata":{"refund_id":"{{{ours}}}"}}]}""");

        (await _gateway.FindRefundAsync(StripeCalls.Account(), "pi_1", ours, Ct)).ShouldBe(new(found, status));
        (await _gateway.FindRefundAsync(StripeCalls.Account(), "pi_1", Guid.NewGuid(), Ct)).ShouldBeNull();
        _stripe.Calls.ShouldAllBe(call => call.Query.Contains("payment_intent=pi_1", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Cancelling_a_payment_that_went_through_says_so()
    {
        _stripe.Answer = _ => StripeCalls.Json(HttpStatusCode.BadRequest, """
            {"error":{"type":"invalid_request_error","code":"payment_intent_unexpected_state","message":"No.",
             "payment_intent":{"id":"pi_1","object":"payment_intent","status":"succeeded","amount":3000,"amount_received":2900,"currency":"usd"}}}
            """);

        var kept = await _gateway.CancelAsync(StripeCalls.Account(), "pi_1", Ct);

        (kept.State, kept.Received).ShouldBe((PaymentState.Succeeded, new Money(29m, "USD")));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, "some_code", PaymentFailure.Refused)]
    [InlineData(HttpStatusCode.Unauthorized, "some_code", PaymentFailure.NotSetUp)]
    [InlineData(HttpStatusCode.Forbidden, "some_code", PaymentFailure.NotSetUp)]
    [InlineData(HttpStatusCode.BadRequest, "amount_too_small", PaymentFailure.AmountTooSmall)]
    [InlineData(HttpStatusCode.BadRequest, "charge_already_refunded", PaymentFailure.AlreadyRefunded)]
    [InlineData(HttpStatusCode.TooManyRequests, "some_code", PaymentFailure.Unknown)]
    [InlineData(HttpStatusCode.InternalServerError, "amount_too_small", PaymentFailure.Unknown)]
    public async Task A_failed_call_says_why_and_repeats_no_message(HttpStatusCode status, string code, PaymentFailure reason)
    {
        _stripe.Answer = _ => StripeCalls.Json(status, $$$"""{"error":{"type":"some_error","code":"{{{code}}}","message":"Invalid API Key provided: sk_test_us"}}""");

        var failure = await Should.ThrowAsync<PaymentProviderException>(() => _gateway.StartAsync(StripeCalls.Account(), Payment, Ct));

        failure.Reason.ShouldBe(reason);
        failure.Message.ShouldContain(code);
        failure.ToString().ShouldNotContain("sk_test_us");
    }

    [Fact]
    public async Task An_unreachable_provider_may_have_done_the_work()
    {
        _stripe.Answer = _ => throw new HttpRequestException("No such host.");

        (await Should.ThrowAsync<PaymentProviderException>(() => _gateway.StartAsync(StripeCalls.Account(), Payment, Ct))).Reason.ShouldBe(PaymentFailure.Unknown);
        _stripe.Calls.Select(call => call.IdempotencyKey).Distinct().Count().ShouldBe(1, "each try must be the same call");
    }

    [Fact]
    public async Task A_cancelled_caller_is_not_a_provider_failure()
    {
        using var stopped = new CancellationTokenSource();
        await stopped.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => _gateway.StartAsync(StripeCalls.Account(), Payment, stopped.Token));
    }

    [Theory]
    [InlineData(null, PaymentMode.Test)]
    [InlineData("", PaymentMode.Test)]
    [InlineData("sk_live_1", PaymentMode.Test)]
    [InlineData("rk_live_1", PaymentMode.Test)]
    [InlineData("sk_test_1", PaymentMode.Live)]
    [InlineData("sk_test_1\n", PaymentMode.Test)]
    public async Task A_missing_key_or_one_for_the_other_mode_is_never_used(string? key, PaymentMode mode)
    {
        var failure = await Should.ThrowAsync<PaymentProviderException>(() =>
            _stripe.Gateway(key).CancelAsync(StripeCalls.Account(mode: mode), "pi_1", Ct));

        failure.Message.ShouldContain("Payments:Stripe:US:SecretKey");
        if (!string.IsNullOrEmpty(key))
        {
            failure.Message.ShouldNotContain(key);
        }

        _stripe.Calls.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("sk_test_us")]
    [InlineData("pk_live_us")]
    public async Task A_wrong_publishable_key_never_reaches_the_browser(string key)
    {
        var failure = await Should.ThrowAsync<PaymentProviderException>(() =>
            _stripe.Gateway(usPublicKey: key).StartAsync(StripeCalls.Account(), Payment, Ct));

        failure.Reason.ShouldBe(PaymentFailure.NotSetUp);
        failure.Message.ShouldContain("Payments:Stripe:US:PublishableKey");
        _stripe.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_payment_that_was_still_processing_can_be_cancelled_later()
    {
        _stripe.Answer = _ => StripeCalls.Json(HttpStatusCode.BadRequest, """
            {"error":{"type":"invalid_request_error","code":"payment_intent_unexpected_state",
             "payment_intent":{"id":"pi_1","object":"payment_intent","status":"processing"}}}
            """);
        (await _gateway.CancelAsync(StripeCalls.Account(), "pi_1", Ct)).State.ShouldBe(PaymentState.Processing);

        _stripe.Answer = null;
        (await _gateway.CancelAsync(StripeCalls.Account(), "pi_1", Ct)).State.ShouldBe(PaymentState.Cancelled);
    }

    [Fact]
    public async Task An_account_pinned_to_another_version_is_refused()
    {
        await Should.ThrowAsync<PaymentProviderException>(() =>
            _gateway.StartAsync(StripeCalls.Account(version: "2025-01-01.acacia"), Payment, Ct));

        _stripe.Calls.ShouldBeEmpty();
    }
}
