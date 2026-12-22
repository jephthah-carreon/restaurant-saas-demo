using Demo.Platform.Tenancy;

namespace Demo.Platform.Menus;

/// <summary>A modifier group offered on an item, with the item's own limits where they differ from the group's.</summary>
public sealed class MenuItemModifierGroup : ITenantOwned
{
    public Guid TenantId { get; init; }

    public Guid MenuItemId { get; init; }

    public Guid ModifierGroupId { get; init; }

    /// <summary>The place on the item, lowest first.</summary>
    public int SortOrder { get; set; }

    public int? MinSelections { get; set; }

    public int? MaxSelections { get; set; }
}
