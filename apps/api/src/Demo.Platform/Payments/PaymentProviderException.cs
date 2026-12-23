namespace Demo.Platform.Payments;

/// <summary>Why a payment provider didn't do what was asked.</summary>
public enum PaymentFailure
{
    /// <summary>
    /// The provider was down, busy or silent. The work may have been done all the same, so only the same call with the
    /// same id is safe, and nothing held for it may be let go.
    /// </summary>
    Unknown,

    /// <summary>The provider said no, and nothing was done.</summary>
    Refused,

    /// <summary>The amount is under the least the provider takes.</summary>
    AmountTooSmall,

    /// <summary>The whole payment was given back before, perhaps by this very refund.</summary>
    AlreadyRefunded,

    /// <summary>Our own settings are wrong, such as a missing key. The provider wasn't called.</summary>
    NotSetUp,
}

/// <summary>
/// A payment provider refused a call or couldn't be reached. The message holds codes only, so it can be logged.
/// </summary>
public sealed class PaymentProviderException : Exception
{
    public PaymentProviderException()
    {
    }

    public PaymentProviderException(string message)
        : base(message)
    {
    }

    public PaymentProviderException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public PaymentProviderException(PaymentFailure reason, string message)
        : base(message) =>
        Reason = reason;

    public PaymentFailure Reason { get; }
}
