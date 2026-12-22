using Demo.Platform.Data;
using Demo.Platform.Tenancy;

namespace Demo.Platform.Taxes;

/// <summary>How something sold is taxed; each tax applies to some of these (D10.5).</summary>
public enum TaxCategoryKind
{
    /// <summary>Restaurant food and drinks made there, fountain drinks included.</summary>
    PreparedFood,

    /// <summary>Canned and bottled soft drinks, which Chicago taxes further.</summary>
    SoftDrink,

    /// <summary>Not taxed anywhere.</summary>
    NonTaxable,

    /// <summary>What a store charges to deliver. Not for menu items.</summary>
    DeliveryFee,

    /// <summary>A surcharge for a day or a public holiday. Not for menu items.</summary>
    Surcharge,
}

/// <summary>One of a tenant's tax categories, which its menu items carry. Charges have a kind but no row here.</summary>
public sealed class TaxCategory : IHasStandardColumns, ITenantOwned
{
    public const int MaxNameLength = 60;

    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    /// <summary>Which category this is, unique within the tenant.</summary>
    public required TaxCategoryKind Kind { get; init; }

    public required string Name { get; set; }

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];
}
