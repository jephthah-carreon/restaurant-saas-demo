using Demo.Platform.Monetary;
using Demo.Platform.Payments;
using Demo.Platform.Tenancy;

namespace Demo.UnitTests.Payments;

/// <summary>
/// What every provider must do (D22.2). The Stripe adapter runs it against recorded answers here; a nightly run against
/// Stripe's own test mode comes with the test accounts.
/// </summary>
public abstract class PaymentGatewayContractTests
{
    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected static NewPayment Payment { get; } = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new Money(43.31m, "USD"));

    protected abstract IPaymentGateway Gateway { get; }

    [Fact]
    public async Task A_started_payment_waits_for_the_customer_and_has_what_the_browser_needs()
    {
        var started = await Gateway.StartAsync(StripeCalls.Account(), Payment, Ct);

        started.ProviderPaymentId.ShouldNotBeNullOrWhiteSpace();
        started.ProviderPaymentId.Length.ShouldBeLessThanOrEqualTo(Demo.Platform.Payments.Payment.MaxProviderPaymentIdLength);
        started.State.ShouldBe(PaymentState.Pending);
        started.ClientSecret.ShouldNotBeNullOrWhiteSpace();
        started.ToString().ShouldNotContain(started.ClientSecret);
    }

    [Fact]
    public async Task Starting_the_same_payment_twice_gives_the_same_one()
    {
        var first = await Gateway.StartAsync(StripeCalls.Account(), Payment, Ct);
        var again = await Gateway.StartAsync(StripeCalls.Account(), Payment, Ct);
        var other = await Gateway.StartAsync(StripeCalls.Account(), Payment with { PaymentId = Guid.NewGuid() }, Ct);

        again.ShouldBe(first);
        other.ProviderPaymentId.ShouldNotBe(first.ProviderPaymentId);
    }

    [Theory]
    [InlineData(0, "USD", PaymentFailure.AmountTooSmall)]
    [InlineData(-5, "USD", PaymentFailure.AmountTooSmall)]
    [InlineData(5, "AUD", PaymentFailure.NotSetUp)]
    public async Task An_amount_the_account_cant_take_is_refused(int amount, string currency, PaymentFailure reason)
    {
        var money = new Money(amount, currency);

        var payment = await Should.ThrowAsync<PaymentProviderException>(() =>
            Gateway.StartAsync(StripeCalls.Account(), Payment with { Amount = money }, Ct));
        var refund = await Should.ThrowAsync<PaymentProviderException>(() =>
            Gateway.RefundAsync(StripeCalls.Account(), new(Guid.NewGuid(), Payment.OrderId, Payment.TenantId, "pi_1", money), Ct));

        (payment.Reason, refund.Reason).ShouldBe((reason, reason));
    }

    [Fact]
    public async Task Less_than_a_card_can_be_charged_is_refused_but_can_be_given_back()
    {
        var money = new Money(0.49m, "USD");

        var payment = await Should.ThrowAsync<PaymentProviderException>(() =>
            Gateway.StartAsync(StripeCalls.Account(), Payment with { Amount = money }, Ct));
        await Gateway.StartAsync(StripeCalls.Account(), Payment with { Amount = new(0.50m, "USD") }, Ct);
        await Gateway.RefundAsync(StripeCalls.Account(), new(Guid.NewGuid(), Payment.OrderId, Payment.TenantId, "pi_1", money), Ct);

        payment.Reason.ShouldBe(PaymentFailure.AmountTooSmall);
    }

    [Theory]
    [InlineData("AUD")]
    [InlineData("NZD")]
    public async Task The_australian_account_takes_new_zealand_dollars_too(string currency)
    {
        var started = await Gateway.StartAsync(StripeCalls.Account(Market.AU), Payment with { Amount = new(12.50m, currency) }, Ct);

        started.State.ShouldBe(PaymentState.Pending);
    }

    [Fact]
    public async Task A_payment_can_be_looked_up_with_what_the_browser_needs()
    {
        var started = await Gateway.StartAsync(StripeCalls.Account(), Payment, Ct);

        var found = await Gateway.FindAsync(StripeCalls.Account(), started.ProviderPaymentId, Ct);

        (found.ProviderPaymentId, found.ClientSecret, found.PublicKey).ShouldBe((started.ProviderPaymentId, started.ClientSecret, started.PublicKey));
    }

    [Fact]
    public async Task An_unfinished_payment_can_be_cancelled()
    {
        var started = await Gateway.StartAsync(StripeCalls.Account(), Payment, Ct);

        var cancelled = await Gateway.CancelAsync(StripeCalls.Account(), started.ProviderPaymentId, Ct);

        cancelled.ProviderPaymentId.ShouldBe(started.ProviderPaymentId);
        cancelled.State.ShouldBe(PaymentState.Cancelled);
    }

    [Fact]
    public async Task The_same_refund_twice_gives_the_money_back_once()
    {
        var started = await Gateway.StartAsync(StripeCalls.Account(), Payment, Ct);
        var refund = new NewRefund(Guid.NewGuid(), Payment.OrderId, Payment.TenantId, started.ProviderPaymentId, new Money(5m, "USD"));

        var first = await Gateway.RefundAsync(StripeCalls.Account(), refund, Ct);
        var again = await Gateway.RefundAsync(StripeCalls.Account(), refund, Ct);

        first.Status.ShouldBe(RefundStatus.Succeeded);
        again.ShouldBe(first);
    }
}
