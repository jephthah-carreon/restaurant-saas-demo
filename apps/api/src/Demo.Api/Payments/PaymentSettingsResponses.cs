using Demo.Api.Concurrency;
using Demo.Platform.Payments;
using Demo.Platform.Tenancy;

namespace Demo.Api.Payments;

/// <summary>The restaurant's payment account and the payment settings of the stores you work in.</summary>
/// <param name="Account">The platform account payments go to.</param>
/// <param name="Currency">The restaurant's currency, which amounts such as the delivery fee are in.</param>
/// <param name="Notice">What the demo does with payments, to show beside the settings.</param>
/// <param name="Stores">Each store's settings, by name.</param>
/// <param name="CanChange">Whether you can change them.</param>
/// <param name="ReadOnlyReason">Why you can't, when you can't.</param>
public sealed record PaymentSettingsResponse(
    PaymentAccountResponse Account, string Currency, string Notice, IReadOnlyList<StorePaymentSettingsResponse> Stores, bool CanChange, string? ReadOnlyReason);

/// <summary>The platform payment account for the restaurant's market (D10.1).</summary>
/// <param name="Market">The market the account serves.</param>
/// <param name="Provider">The payment provider.</param>
/// <param name="Mode">Test or live payments.</param>
/// <param name="Currency">The account's default ISO 4217 code; a restaurant may trade in another currency of its market.</param>
public sealed record PaymentAccountResponse(Market Market, string Provider, PaymentMode Mode, string Currency);

/// <summary>How one store takes payment.</summary>
/// <param name="StoreId">The store.</param>
/// <param name="StoreName">The store's name.</param>
/// <param name="WebCard">The storefront takes cards.</param>
/// <param name="WebWallets">The storefront takes wallets such as Apple Pay and Google Pay.</param>
/// <param name="PosCash">POS terminals take cash.</param>
/// <param name="PosCard">POS terminals take cards on a reader.</param>
/// <param name="KioskCard">Kiosks take cards on a reader.</param>
/// <param name="TipsEnabled">Customers are offered a tip.</param>
/// <param name="TipPercentages">The tip choices, as whole percents.</param>
/// <param name="SurchargeBasisPoints">The card surcharge in hundredths of a percent.</param>
/// <param name="DeliveryFeeMinor">The delivery fee in minor units of the restaurant's currency.</param>
/// <param name="Saved">Whether anyone has saved settings for the store; until then these are the defaults.</param>
/// <param name="Etag">The value to send in If-Match to change them.</param>
public sealed record StorePaymentSettingsResponse(
    Guid StoreId,
    string StoreName,
    bool WebCard,
    bool WebWallets,
    bool PosCash,
    bool PosCard,
    bool KioskCard,
    bool TipsEnabled,
    IReadOnlyList<int> TipPercentages,
    int SurchargeBasisPoints,
    long DeliveryFeeMinor,
    bool Saved,
    string Etag)
{
    /// <summary>The ETag of a store nobody has saved settings for: eight zero bytes, which no row version ever is.</summary>
    internal static readonly string NeverSavedEtag = ETags.For(new byte[8]);

    internal static StorePaymentSettingsResponse From(Guid storeId, string storeName, StorePaymentSettings? settings)
    {
        var shown = settings ?? StorePaymentSettings.Default(storeId);
        return new(
            storeId,
            storeName,
            shown.WebCard,
            shown.WebWallets,
            shown.PosCash,
            shown.PosCard,
            shown.KioskCard,
            shown.TipsEnabled,
            [.. shown.TipPercentages],
            shown.SurchargeBasisPoints,
            shown.DeliveryFeeMinor,
            settings is not null,
            settings is null ? NeverSavedEtag : ETags.For(settings.RowVersion));
    }
}

/// <summary>A store's payment settings. Each field is required; they are nullable so an unknown store answers 404 first.</summary>
public sealed record UpdateStorePaymentSettingsRequest
{
    /// <summary>The storefront takes cards.</summary>
    public bool? WebCard { get; init; }

    /// <summary>The storefront takes wallets such as Apple Pay and Google Pay.</summary>
    public bool? WebWallets { get; init; }

    /// <summary>POS terminals take cash.</summary>
    public bool? PosCash { get; init; }

    /// <summary>POS terminals take cards on a reader.</summary>
    public bool? PosCard { get; init; }

    /// <summary>Kiosks take cards on a reader.</summary>
    public bool? KioskCard { get; init; }

    /// <summary>Customers are offered a tip.</summary>
    public bool? TipsEnabled { get; init; }

    /// <summary>One to three different whole percents from 1 to 50, checked even with tips off.</summary>
    public IReadOnlyList<int>? TipPercentages { get; init; }

    /// <summary>The card surcharge in hundredths of a percent, 0 to 1000 (10 %).</summary>
    public int? SurchargeBasisPoints { get; init; }

    /// <summary>The delivery fee in minor units of the restaurant's currency, 0 to 10000.</summary>
    public long? DeliveryFeeMinor { get; init; }
}
