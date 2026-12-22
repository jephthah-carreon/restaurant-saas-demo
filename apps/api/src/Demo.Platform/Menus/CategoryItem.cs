using Demo.Platform.Tenancy;

namespace Demo.Platform.Menus;

/// <summary>An item in a category. An item can sit in several.</summary>
public sealed class CategoryItem : ITenantOwned
{
    public Guid TenantId { get; init; }

    public Guid CategoryId { get; init; }

    public Guid MenuItemId { get; init; }

    /// <summary>The place in the category, lowest first.</summary>
    public int SortOrder { get; set; }
}
