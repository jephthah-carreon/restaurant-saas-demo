using Demo.Platform.Payments;

namespace Demo.Integrations.Payments;

/// <summary>
/// Takes no money and calls nobody: local work, CI and the demo pay with it. It keeps nothing, so each id comes from our
/// own row and the same call always gets the same answer, in every process. It can't know
/// that a payment went through, so cancelling always works; a test of paying at that moment needs its own stand-in.
/// </summary>
public sealed class TestPaymentGateway : IPaymentGateway
{
    public string Provider => PaymentProviders.Test;

    public string? PublicKeyOf(PaymentAccount account) => null;

    public Task<ProviderPayment> StartAsync(PaymentAccount account, NewPayment payment, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(payment);
        PaymentChecks.Amount(account, payment.Amount);
        var id = $"test_pi_{payment.PaymentId:N}";
        return Task.FromResult(new ProviderPayment(id, PaymentState.Pending, SecretOf(id)));
    }

    /// <summary>It keeps nothing, so a payment it is asked about is always one to pay.</summary>
    public Task<ProviderPayment> FindAsync(PaymentAccount account, string providerPaymentId, CancellationToken cancellationToken) =>
        Task.FromResult(new ProviderPayment(providerPaymentId, PaymentState.Pending, SecretOf(providerPaymentId)));

    public Task<ProviderPayment> CancelAsync(PaymentAccount account, string providerPaymentId, CancellationToken cancellationToken) =>
        Task.FromResult(new ProviderPayment(providerPaymentId, PaymentState.Cancelled));

    private static string SecretOf(string providerPaymentId) => $"{providerPaymentId}_secret";

    public Task<ProviderRefund> RefundAsync(PaymentAccount account, NewRefund refund, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(refund);
        PaymentChecks.Amount(account, refund.Amount);
        return Task.FromResult(new ProviderRefund($"test_re_{refund.RefundId:N}", RefundStatus.Succeeded));
    }

    public Task<ProviderRefund?> FindRefundAsync(PaymentAccount account, string providerPaymentId, Guid refundId, CancellationToken cancellationToken) =>
        Task.FromResult<ProviderRefund?>(null);
}
