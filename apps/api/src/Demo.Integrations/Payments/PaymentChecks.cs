using Demo.Platform.Monetary;
using Demo.Platform.Payments;
using Demo.Platform.Tenancy;

namespace Demo.Integrations.Payments;

/// <summary>What every provider refuses before it is called, so the test one is no more lenient than the real one.</summary>
internal static class PaymentChecks
{
    public static void Amount(PaymentAccount account, Money amount)
    {
        if (amount.Minor <= 0)
        {
            throw new PaymentProviderException(PaymentFailure.AmountTooSmall, "The amount must be more than zero.");
        }

        if (!account.Market.Currencies().Contains(amount.Currency))
        {
            throw new PaymentProviderException(
                PaymentFailure.NotSetUp, $"The {account.Market} account takes {string.Join(" and ", account.Market.Currencies())}, not {amount.Currency}.");
        }
    }
}
