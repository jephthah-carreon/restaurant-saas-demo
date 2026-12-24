using Demo.Platform.Access;
using Demo.Platform.Data;
using Demo.Platform.Tenancy;

namespace Demo.Platform.Payments;

/// <summary>
/// How one store takes payment (D1.12d): the methods each order source accepts, tips, the delivery fee and a day or
/// holiday surcharge.
/// A store without a row uses <see cref="Default"/>.
/// </summary>
public sealed class StorePaymentSettings : IHasStandardColumns, ITenantOwned, IStoreOwned
{
    public const int MinTipPercent = 1;

    public const int MaxTipPercent = 50;

    public const int MaxTipPresets = 3;

    public const long MaxDeliveryFeeMinor = 10_000;

    public const int MaxSurchargeNameLength = 40;

    public const decimal MaxSurchargePercent = 25;

    public const int MaxSurchargeDates = 40;

    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    public Guid StoreId { get; init; }

    /// <summary>The storefront takes cards.</summary>
    public bool WebCard { get; set; } = true;

    /// <summary>The storefront takes wallets such as Apple Pay and Google Pay.</summary>
    public bool WebWallets { get; set; } = true;

    /// <summary>POS terminals take cash.</summary>
    public bool PosCash { get; set; } = true;

    /// <summary>POS terminals take cards on a reader.</summary>
    public bool PosCard { get; set; } = true;

    /// <summary>Kiosks take cards on a reader.</summary>
    public bool KioskCard { get; set; } = true;

    public bool TipsEnabled { get; set; }

    /// <summary>The tip choices offered, as whole percents.</summary>
    public List<int> TipPercentages { get; set; } = [10, 15, 20];

    /// <summary>The delivery fee in the tenant's currency, in minor units.</summary>
    public long DeliveryFeeMinor { get; set; }

    /// <summary>What receipts call the surcharge; <see langword="null"/> when the store has none (D10.5).</summary>
    public string? SurchargeName { get; set; }

    /// <summary>What the surcharge adds to the items, in percent.</summary>
    public decimal SurchargePercent { get; set; }

    public bool SurchargeOnSundays { get; set; }

    /// <summary>The holidays the surcharge applies on, on the store's calendar.</summary>
    public List<DateOnly> SurchargeDates { get; set; } = [];

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    /// <summary>The surcharge on a day of the store's calendar; <see langword="null"/> for none.</summary>
    public StoreSurcharge? SurchargeOn(DateOnly date) =>
        SurchargeName is { } name && ((SurchargeOnSundays && date.DayOfWeek == DayOfWeek.Sunday) || SurchargeDates.Contains(date))
            ? new(name, SurchargePercent)
            : null;

    /// <summary>The settings of a store nobody has saved settings for.</summary>
    public static StorePaymentSettings Default(Guid storeId) => new() { StoreId = storeId };
}
