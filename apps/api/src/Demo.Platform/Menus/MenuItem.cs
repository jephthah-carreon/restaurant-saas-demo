using Demo.Platform.Data;
using Demo.Platform.Tenancy;

namespace Demo.Platform.Menus;

/// <summary>What an item suits or warns about.</summary>
public enum DietaryTag
{
    Vegetarian,
    Vegan,
    GlutenFree,
    ContainsNuts,
    Spicy,
}

/// <summary>Something the tenant sells at every store, unless a store hides it.</summary>
public sealed class MenuItem : IHasStandardColumns, ITenantOwned, IArchivable
{
    public const int MaxNameLength = 100;

    public const int MaxPresetImageKeyLength = 50;

    public const int MaxDescriptionLength = 500;

    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    public required string Name { get; set; }

    public string? Description { get; set; }

    /// <summary>The price before modifiers, in the tenant's currency; a store can set its own.</summary>
    public required decimal BasePrice { get; set; }

    public required Guid TaxCategoryId { get; set; }

    public List<DietaryTag> DietaryTags { get; set; } = [];

    /// <summary>Its uploaded photo; <see langword="null"/> for none.</summary>
    public Guid? ImageId { get; set; }

    /// <summary>The key of the preset image it shows when it has no photo of its own; <see langword="null"/> for none.</summary>
    public string? PresetImageKey { get; set; }

    public DateTime? ArchivedAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];
}
