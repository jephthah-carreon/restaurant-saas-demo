using Demo.Platform.Monetary;
using Demo.Platform.Payments;

namespace Demo.IntegrationTests.Checkout;

/// <summary>A payment provider that answers as a test says, and otherwise as if all went well.</summary>
internal sealed class ScriptedGateway : IPaymentGateway
{
    public List<string> Calls { get; } = [];

    public PaymentFailure? StartFails { get; set; }

    public PaymentFailure? CancelFails { get; set; }

    public PaymentFailure? CancelFailsOnce { get; set; }

    /// <summary>Runs once while a payment is being cancelled, before the answer.</summary>
    public Func<Task>? WhileCancelling { get; set; }

    /// <summary>Runs while a payment is being started, before its answer.</summary>
    public Func<Task>? WhileStarting { get; set; }

    /// <summary>What the provider says of a payment that is cancelled.</summary>
    public PaymentState Cancelling { get; set; } = PaymentState.Cancelled;

    /// <summary>What came in for a payment that succeeded.</summary>
    public Money Received { get; set; } = Money.FromMinor(3000, "USD");

    /// <summary>What the provider says of a payment it is asked about.</summary>
    public PaymentState Finding { get; set; } = PaymentState.Pending;

    public PaymentFailure? FindFails { get; set; }

    public PaymentFailure? RefundFails { get; set; }

    /// <summary>The refund that fails in a way nobody thought of.</summary>
    public Guid? BreaksOn { get; set; }

    /// <summary>Runs once while money is being given back, before the answer.</summary>
    public Func<Task>? WhileRefunding { get; set; }

    /// <summary>What the provider says of a refund.</summary>
    public RefundStatus Refunding { get; set; } = RefundStatus.Succeeded;

    /// <summary>The refund the provider turns out to have.</summary>
    public ProviderRefund? Made { get; set; }

    public PaymentFailure? FindRefundFails { get; set; }

    public string Provider { get; set; } = PaymentProviders.Test;

    public string? PublicKeyOf(PaymentAccount account) => "public";

    public Task<ProviderPayment> FindAsync(PaymentAccount account, string providerPaymentId, CancellationToken cancellationToken) =>
        FindFails is { } reason
            ? throw new PaymentProviderException(reason, "The test says so.")
            : Task.FromResult(new ProviderPayment(providerPaymentId, Finding, "secret", "public"));

    public async Task<ProviderPayment> StartAsync(PaymentAccount account, NewPayment payment, CancellationToken cancellationToken)
    {
        if (WhileStarting is { } work)
        {
            WhileStarting = null;
            await work();
        }

        if (StartFails is { } reason)
        {
            throw new PaymentProviderException(reason, "The test says so.");
        }

        Calls.Add($"start {payment.Amount.Minor} {payment.Amount.Currency}");
        return new($"pi_{payment.PaymentId:N}", PaymentState.Pending, "secret") { PublicKey = "public" };
    }

    public async Task<ProviderPayment> CancelAsync(PaymentAccount account, string providerPaymentId, CancellationToken cancellationToken)
    {
        if (WhileCancelling is { } work)
        {
            WhileCancelling = null;
            await work();
        }

        if ((CancelFails ?? CancelFailsOnce) is { } reason)
        {
            CancelFailsOnce = null;
            throw new PaymentProviderException(reason, "The test says so.");
        }

        Calls.Add($"cancel {providerPaymentId}");
        return new(providerPaymentId, Cancelling) { Received = Cancelling == PaymentState.Succeeded ? Received : null };
    }

    public Task<ProviderRefund?> FindRefundAsync(PaymentAccount account, string providerPaymentId, Guid refundId, CancellationToken cancellationToken) =>
        FindRefundFails is { } reason ? throw new PaymentProviderException(reason, "The test says so.") : Task.FromResult(Made);

    public async Task<ProviderRefund> RefundAsync(PaymentAccount account, NewRefund refund, CancellationToken cancellationToken)
    {
        if (WhileRefunding is { } work)
        {
            WhileRefunding = null;
            await work();
        }

        if (refund.RefundId == BreaksOn)
        {
            throw new InvalidOperationException("Something nobody thought of.");
        }

        if (RefundFails is { } reason)
        {
            throw new PaymentProviderException(reason, "The test says so.");
        }

        Calls.Add($"refund {refund.RefundId:N} {refund.Amount.Minor} {refund.Amount.Currency}");
        return new($"re_{refund.RefundId:N}", Refunding);
    }
}
