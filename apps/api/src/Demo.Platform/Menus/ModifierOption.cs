using Demo.Platform.Data;
using Demo.Platform.Tenancy;

namespace Demo.Platform.Menus;

/// <summary>One choice in a modifier group, such as "Onion rings".</summary>
public sealed class ModifierOption : IHasStandardColumns, ITenantOwned, IArchivable
{
    public const int MaxNameLength = 60;

    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    public Guid ModifierGroupId { get; init; }

    public required string Name { get; set; }

    /// <summary>What the option adds to the item's price, in the tenant's currency; a store can set its own.</summary>
    public decimal PriceDelta { get; set; }

    /// <summary>The option's own tax category; <see langword="null"/> uses the item's.</summary>
    public Guid? TaxCategoryId { get; set; }

    /// <summary>
    /// The standard item this option of a combo stands for. It brings its own choices and tax category, and it is sold out
    /// or hidden with the item. <see langword="null"/> for a plain choice.
    /// </summary>
    public Guid? LinkedMenuItemId { get; set; }

    /// <summary>Chosen until the customer changes it.</summary>
    public bool IsDefault { get; set; }

    /// <summary>The place in the group, lowest first.</summary>
    public int SortOrder { get; set; }

    public DateTime? ArchivedAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];
}
