using Demo.Api.Concurrency;
using Demo.Platform.Menus;
using Demo.Platform.Monetary;
using Demo.Platform.Taxes;

namespace Demo.Api.Menus;

/// <summary>The restaurant's menu, and what you can change on it.</summary>
/// <param name="Currency">The currency of every price on it.</param>
/// <param name="CanChange">Whether you can change it.</param>
/// <param name="ReadOnlyReason">Why you can't, to show beside it; null when you can.</param>
/// <param name="TextLocked">A shared demo restaurant: names and descriptions stay as they are, and categories and modifier groups can't be added or archived.</param>
/// <param name="CanUploadPhotos">Whether an item can show a photo of its own. Demo restaurants use the preset images only.</param>
/// <param name="TaxCategories">The tax categories an item or option can have.</param>
/// <param name="Categories">The categories, in menu order.</param>
/// <param name="CategoryOrderEtag">The version of that order, to send in If-Match when changing it.</param>
/// <param name="Items">Every item, by name.</param>
/// <param name="ModifierGroups">Every modifier group, by name.</param>
/// <param name="PresetImages">The images any item can show without an upload.</param>
/// <param name="Limits">How much the menu can hold.</param>
public sealed record MenuResponse(
    string Currency,
    bool CanChange,
    string? ReadOnlyReason,
    bool TextLocked,
    bool CanUploadPhotos,
    IReadOnlyList<TaxCategoryResponse> TaxCategories,
    IReadOnlyList<CategoryResponse> Categories,
    string CategoryOrderEtag,
    IReadOnlyList<MenuItemResponse> Items,
    IReadOnlyList<ModifierGroupResponse> ModifierGroups,
    IReadOnlyList<PresetImageResponse> PresetImages,
    MenuLimitsResponse Limits);

/// <summary>A ready-made image for an item.</summary>
/// <param name="Key">The image's key, to send when saving an item with it.</param>
/// <param name="Name">What it shows.</param>
/// <param name="Url">Where to get it.</param>
public sealed record PresetImageResponse(string Key, string Name, string Url);

/// <summary>How much a menu can hold.</summary>
/// <param name="Categories">Categories.</param>
/// <param name="Items">Items.</param>
/// <param name="ModifierGroups">Modifier groups.</param>
/// <param name="OptionsPerGroup">Options in one modifier group.</param>
public sealed record MenuLimitsResponse(int Categories, int Items, int ModifierGroups, int OptionsPerGroup);

/// <summary>How something on the menu is taxed.</summary>
/// <param name="Id">The tax category's id.</param>
/// <param name="Kind">Which category it is.</param>
/// <param name="Name">What to call it.</param>
public sealed record TaxCategoryResponse(Guid Id, TaxCategoryKind Kind, string Name);

/// <summary>A section of the menu.</summary>
/// <param name="Id">The category's id.</param>
/// <param name="Name">Its name.</param>
/// <param name="ItemIds">The items in it, in order.</param>
/// <param name="Etag">The version to send in If-Match when renaming or archiving it.</param>
/// <param name="ItemOrderEtag">The version of its items' order, to send in If-Match when changing that order.</param>
public sealed record CategoryResponse(Guid Id, string Name, IReadOnlyList<Guid> ItemIds, string Etag, string ItemOrderEtag)
{
    internal static CategoryResponse From(Category category, IReadOnlyList<Guid> itemIds) =>
        new(category.Id, category.Name, itemIds, ETags.For(category.RowVersion), ETags.For(ETags.VersionOf(itemIds)));
}

/// <summary>Something the restaurant sells.</summary>
/// <param name="Id">The item's id.</param>
/// <param name="Kind">Whether it is a combo. It never changes.</param>
/// <param name="Name">Its name.</param>
/// <param name="Description">What it is; null for none.</param>
/// <param name="BasePrice">The price before modifiers, at stores without their own.</param>
/// <param name="TaxCategoryId">How it is taxed.</param>
/// <param name="DietaryTags">What it suits or warns about.</param>
/// <param name="CategoryIds">The categories it is in, in menu order.</param>
/// <param name="ModifierGroups">The choices it offers, in order.</param>
/// <param name="Image">Its photo or preset image; null for none.</param>
/// <param name="MealUpgradeComboId">The combo offered to who buys it alone; null for none. It is only offered while the item is one of its options.</param>
/// <param name="Etag">The version to send in If-Match when changing or archiving it.</param>
public sealed record MenuItemResponse(
    Guid Id,
    MenuItemKind Kind,
    string Name,
    string? Description,
    Money BasePrice,
    Guid TaxCategoryId,
    IReadOnlyList<DietaryTag> DietaryTags,
    IReadOnlyList<Guid> CategoryIds,
    IReadOnlyList<ItemModifierGroupResponse> ModifierGroups,
    MenuImageResponse? Image,
    Guid? MealUpgradeComboId,
    string Etag)
{
    internal static MenuItemResponse From(
        MenuItem item, string currency, IEnumerable<Guid> categoryIds, IEnumerable<MenuItemModifierGroup> groups, MenuImageResponse? image) => new(
        item.Id,
        item.Kind,
        item.Name,
        item.Description,
        new Money(item.BasePrice, currency),
        item.TaxCategoryId,
        item.DietaryTags,
        [.. categoryIds],
        [.. groups.OrderBy(link => link.SortOrder).Select(link => new ItemModifierGroupResponse(link.ModifierGroupId, link.MinSelections, link.MaxSelections))],
        image,
        item.MealUpgradeComboId,
        ETags.For(item.RowVersion));
}

/// <summary>A ready-made dish to add to the menu as it is.</summary>
/// <param name="Key">The dish's key, to send when adding it.</param>
/// <param name="Name">Its name.</param>
/// <param name="Description">What it is.</param>
/// <param name="SuggestedPrice">A price to start from.</param>
/// <param name="TaxCategoryId">How it is taxed.</param>
/// <param name="DietaryTags">What it suits or warns about.</param>
/// <param name="ImageKey">The preset image it comes with.</param>
/// <param name="OnMenu">Whether the menu already has an item with its name.</param>
public sealed record PresetDishResponse(
    string Key,
    string Name,
    string Description,
    Money SuggestedPrice,
    Guid TaxCategoryId,
    IReadOnlyList<DietaryTag> DietaryTags,
    string ImageKey,
    bool OnMenu);

/// <summary>A modifier group on an item.</summary>
/// <param name="ModifierGroupId">The group.</param>
/// <param name="MinSelections">The fewest options to choose on this item; null uses the group's.</param>
/// <param name="MaxSelections">The most options to choose on this item; null uses the group's.</param>
public sealed record ItemModifierGroupResponse(Guid ModifierGroupId, int? MinSelections, int? MaxSelections);

/// <summary>A choice customers make on an item. Items can share one.</summary>
/// <param name="Id">The group's id.</param>
/// <param name="Name">What customers see.</param>
/// <param name="KitchenName">What the kitchen sees; null uses the name.</param>
/// <param name="MinSelections">The fewest options to choose.</param>
/// <param name="MaxSelections">The most options to choose; null for any number.</param>
/// <param name="FreeSelections">How many choices are free before options add their price.</param>
/// <param name="Options">The options, in order.</param>
/// <param name="Etag">The version to send in If-Match when changing the group or its options, or archiving it.</param>
public sealed record ModifierGroupResponse(
    Guid Id,
    string Name,
    string? KitchenName,
    int MinSelections,
    int? MaxSelections,
    int FreeSelections,
    IReadOnlyList<ModifierOptionResponse> Options,
    string Etag)
{
    internal static ModifierGroupResponse From(ModifierGroup group, string currency, IEnumerable<ModifierOption> options) => new(
        group.Id,
        group.Name,
        group.KitchenName,
        group.MinSelections,
        group.MaxSelections,
        group.FreeSelections,
        [.. options.OrderBy(option => option.SortOrder).ThenBy(option => option.Id).Select(option =>
            new ModifierOptionResponse(option.Id, option.Name, new Money(option.PriceDelta, currency), option.TaxCategoryId, option.LinkedMenuItemId, option.IsDefault))],
        ETags.For(group.RowVersion));
}

/// <summary>One option of a modifier group.</summary>
/// <param name="Id">The option's id.</param>
/// <param name="Name">Its name.</param>
/// <param name="PriceDelta">What it adds to the item's price.</param>
/// <param name="TaxCategoryId">Its own tax category; null uses the item's. Always null for a part, which is taxed as the item it stands for.</param>
/// <param name="LinkedMenuItemId">The item it stands for in a combo, which may be archived; null for a plain choice.</param>
/// <param name="IsDefault">Chosen until the customer changes it.</param>
public sealed record ModifierOptionResponse(Guid Id, string Name, Money PriceDelta, Guid? TaxCategoryId, Guid? LinkedMenuItemId, bool IsDefault);
