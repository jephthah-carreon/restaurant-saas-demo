using Demo.Platform.Tenancy;
using static Demo.Platform.Taxes.TaxCategoryKind;

namespace Demo.Platform.Taxes;

/// <summary>One tax in a preset, with the rates it has had.</summary>
public sealed record PresetTax(string Code, string Name, IReadOnlyList<TaxCategoryKind> AppliesTo, IReadOnlyList<PresetTaxRate> Rates);

/// <summary>A rate and the first date the demo uses it for, which can be later than the law's.</summary>
public sealed record PresetTaxRate(decimal Rate, DateOnly From, string SourceUrl);

/// <summary>The taxes of a place, for a store there to start from.</summary>
public sealed record TaxPreset(string Key, string Name, Market Market, string Currency, string? TaxIdLabel, string ReceiptTitle, IReadOnlyList<PresetTax> Taxes)
{
    public TaxProfile ProfileFor(Guid storeId) => new() { StoreId = storeId, TaxIdLabel = TaxIdLabel, ReceiptTitle = ReceiptTitle };

    public IReadOnlyList<TaxComponent> ComponentsFor(Guid storeId) =>
    [
        .. from tax in Taxes.Index()
           from rate in tax.Item.Rates
           select new TaxComponent
           {
               StoreId = storeId,
               Code = tax.Item.Code,
               Name = tax.Item.Name,
               Rate = rate.Rate,
               AppliesTo = tax.Item.AppliesTo,
               EffectiveFrom = rate.From,
               SortOrder = tax.Index,
               SourceUrl = rate.SourceUrl,
               CheckedOn = TaxPresets.CheckedOn,
           },
    ];
}

/// <summary>The demo's tax presets (R3). Demo rates, not tax advice.</summary>
public static class TaxPresets
{
    private const string Receipt = "Receipt";

    private const string TaxInvoice = "Tax invoice";

    private const string ChicagoTotal = "https://sales.tax/sales-tax-updates/chicago-sales-tax-10-5-percent-nita-august-2026/";

    private static readonly TaxCategoryKind[] _everythingTaxable = [PreparedFood, SoftDrink, DeliveryFee, Surcharge];

    /// <summary>What Chicago taxes: a delivery fee isn't taxed when customers can also pick up.</summary>
    private static readonly TaxCategoryKind[] _chicagoSales = [PreparedFood, SoftDrink, Surcharge];

    /// <summary>When every rate below was last compared with its source.</summary>
    public static DateOnly CheckedOn { get; } = new(2026, 12, 23);

    public static TaxPreset Chicago { get; } = new("chicago", "Chicago, downtown", Market.US, "USD", null, Receipt,
    [
        new("IL_SALES", "Illinois sales tax", _chicagoSales,
        [
            new(0.1025m, new(2016, 1, 1), ChicagoTotal),
            new(0.1050m, new(2026, 8, 1), ChicagoTotal),
        ]),
        new("CHI_RESTAURANT", "Chicago restaurant tax", _chicagoSales,
            [new(0.005m, new(2020, 1, 1), "https://codelibrary.amlegal.com/codes/chicago/latest/chicago_il/0-0-0-2606398")]),
        new("MPEA_FOOD", "MPEA food and beverage tax", _chicagoSales,
            [new(0.01m, new(2016, 1, 1), "https://tax.illinois.gov/research/taxinformation/sales/mpea.html")]),
        new("CHI_SOFT_DRINK", "Chicago soft drink tax", [SoftDrink],
            [new(0.03m, new(2016, 1, 1), "https://tax.illinois.gov/research/taxinformation/sales/softdrink.html")]),
    ]);

    public static TaxPreset Austin { get; } = new("austin", "Austin", Market.US, "USD", null, Receipt,
    [
        new("TX_SALES", "Texas sales tax", _everythingTaxable,
            [new(0.0825m, new(2016, 1, 1), "https://comptroller.texas.gov/taxes/sales/city.php")]),
    ]);

    public static TaxPreset Sydney { get; } = new("sydney", "Sydney", Market.AU, "AUD", TaxNumbers.Abn, TaxInvoice,
    [
        new("AU_GST", "GST", _everythingTaxable,
            [new(0.10m, new(2000, 7, 1), "https://www.ato.gov.au/businesses-and-organisations/gst-excise-and-indirect-taxes/gst/tax-invoices")]),
    ]);

    public static TaxPreset NewZealand { get; } = new("new-zealand", "New Zealand", Market.AU, "NZD", TaxNumbers.NewZealandGst, TaxInvoice,
    [
        new("NZ_GST", "GST", _everythingTaxable, [new(0.15m, new(2010, 10, 1), "https://www.ird.govt.nz/gst")]),
    ]);

    public static IReadOnlyList<TaxPreset> All { get; } = [Chicago, Austin, Sydney, NewZealand];
}
