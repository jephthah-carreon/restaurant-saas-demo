using Demo.Platform.Monetary;

namespace Demo.Platform.Payments;

/// <summary>
/// The least a card can be charged: 0.50 in every currency the markets take, which is Stripe's own limit. Asked before
/// anything else changes, so an order that can't be paid never costs the customer the one before it.
/// </summary>
public static class SmallestCharge
{
    private const long Minor = 50;

    public static bool Allows(Money amount)
    {
        ArgumentNullException.ThrowIfNull(amount);
        return amount.Minor >= Minor;
    }
}
