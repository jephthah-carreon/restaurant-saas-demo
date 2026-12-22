using Demo.Platform.Tenancy;

namespace Demo.Platform.Payments;

/// <summary>Whether a payment account takes test payments or real ones.</summary>
public enum PaymentMode
{
    Test,
    Live,
}

/// <summary>
/// One of the platform's payment provider accounts, one per market (D10.1): every tenant in that market takes payments
/// through it. Its keys stay in secret storage; the row holds only the names to look them up by. Rows change through
/// migrations only.
/// </summary>
public sealed class PaymentAccount
{
    public const int MaxRefLength = 100;

    public Guid Id { get; init; }

    public required Market Market { get; init; }

    /// <summary>The payment provider, such as Stripe.</summary>
    public required string Provider { get; init; }

    /// <summary>The account's id at the provider.</summary>
    public required string ProviderAccountId { get; init; }

    public PaymentMode Mode { get; init; }

    /// <summary>The ISO 4217 code payments are taken in by default.</summary>
    public required string Currency { get; init; }

    /// <summary>The provider API version the platform's client is pinned to.</summary>
    public required string ApiVersion { get; init; }

    /// <summary>The configuration key of the account's secret API key, never the key itself.</summary>
    public required string SecretKeyRef { get; init; }

    /// <summary>The configuration key of the account's webhook signing secret, never the secret itself.</summary>
    public required string WebhookSecretRef { get; init; }
}
