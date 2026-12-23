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

    public string Provider { get; set; } = PaymentProviders.Test;

    public string? PublicKeyOf(PaymentAccount account) => "public";

    public Task<ProviderPayment> FindAsync(PaymentAccount account, string providerPaymentId, CancellationToken cancellationToken) =>
        Task.FromResult(new ProviderPayment(providerPaymentId, PaymentState.Pending, "secret", "public"));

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
        return new(providerPaymentId, Cancelling);
    }

    public Task<ProviderRefund> RefundAsync(PaymentAccount account, NewRefund refund, CancellationToken cancellationToken) => throw new NotSupportedException();
}
