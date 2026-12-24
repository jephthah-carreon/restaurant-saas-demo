using Demo.Platform.Payments;

namespace Demo.Data.Payments;

public static class StoppingPayments
{
    /// <summary>
    /// Stops payments at the provider, so nobody can pay them any more. Answers the state of the first one that can't be
    /// stopped, because it went through or is on its way; <see langword="null"/> when all are.
    /// </summary>
    /// <exception cref="PaymentProviderException">The provider gave no answer, or another one, not in use now, has a payment.</exception>
    public static async Task<PaymentState?> StopAsync(
        this IPaymentGateway gateway, PaymentAccount account, IEnumerable<Payment> payments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(gateway);
        ArgumentNullException.ThrowIfNull(payments);
        foreach (var payment in payments.Where(payment => payment.Status is not (PaymentState.Cancelled or PaymentState.Unused)))
        {
            // The test provider's payments never hold money, so they need no stopping once another is in use.
            if (payment.ProviderPaymentId is not { } id
                || (payment.Provider == PaymentProviders.Test && gateway.Provider != PaymentProviders.Test))
            {
                continue;
            }

            if (payment.Provider != gateway.Provider)
            {
                throw new PaymentProviderException(PaymentFailure.NotSetUp, $"{payment.Provider} has the payment, and it isn't in use now.");
            }

            if ((await gateway.CancelAsync(account, id, cancellationToken)).State is var state and not PaymentState.Cancelled)
            {
                return state;
            }
        }

        return null;
    }
}
