using Demo.Platform.Access;
using Demo.Platform.Data;
using Demo.Platform.Tenancy;

namespace Demo.Platform.Taxes;

/// <summary>
/// How a store deals with tax (D10.5): what its receipts say, and, in its <see cref="TaxComponent"/> rows, the taxes it
/// charges. A store without one charges no tax yet. Whether prices include tax follows from <see cref="Store.TaxMarket"/>.
/// </summary>
public sealed class TaxProfile : IHasStandardColumns, ITenantOwned, IStoreOwned
{
    public const int MaxTaxIdLabelLength = 20;

    public const int MaxTaxIdLength = 30;

    public const int MaxReceiptTitleLength = 40;

    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    public Guid StoreId { get; init; }

    /// <summary>What the tax number is called, such as ABN; <see langword="null"/> when receipts show none.</summary>
    public string? TaxIdLabel { get; set; }

    public string? TaxId { get; set; }

    public required string ReceiptTitle { get; set; }

    /// <summary>Goes up with every change to the store's taxes. Orders don't keep it: they copy the names and rates themselves.</summary>
    public int Version { get; set; } = 1;

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];
}
