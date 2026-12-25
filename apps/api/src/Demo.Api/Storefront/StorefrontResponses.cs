using Demo.Api.Menus;
using Demo.Features.Menus;
using Demo.Platform.Menus;
using Demo.Platform.Monetary;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Demo.Platform.Tenancy;

namespace Demo.Api.Storefront;

/// <summary>A restaurant and the stores that take orders.</summary>
/// <param name="RestaurantName">What the restaurant is called.</param>
/// <param name="Stores">Its stores, by name.</param>
public sealed record StorefrontStoresResponse(string RestaurantName, IReadOnlyList<StorefrontStoreResponse> Stores);

/// <summary>A store, and whether it is open.</summary>
/// <param name="Slug">Its address on this host.</param>
/// <param name="Name">Its name.</param>
/// <param name="TimeZone">The IANA time zone its hours are in.</param>
/// <param name="IsOpen">Whether it is open now.</param>
/// <param name="OpensAt">When a closed store opens next; null when it is open or has no hours.</param>
public sealed record StorefrontStoreResponse(string Slug, string Name, string TimeZone, bool IsOpen, DateTimeOffset? OpensAt);

/// <summary>What a store sells now.</summary>
/// <param name="RestaurantName">What the restaurant is called.</param>
/// <param name="Store">The store.</param>
/// <param name="OrderTypes">The orders it takes online; empty when it only shows its menu.</param>
/// <param name="Currency">The currency of every price on it.</param>
/// <param name="PricesIncludeTax">Whether the prices already hold the tax.</param>
/// <param name="Surcharge">What the store adds to every order today; null for nothing.</param>
/// <param name="Categories">The categories that have something in them, in menu order.</param>
/// <param name="Items">Every item in a category, once.</param>
/// <param name="Parts">Every item that an option of a combo stands for, once.</param>
public sealed record StorefrontMenuResponse(
    string RestaurantName,
    StorefrontStoreResponse Store,
    IReadOnlyList<OrderType> OrderTypes,
    string Currency,
    bool PricesIncludeTax,
    StorefrontSurchargeResponse? Surcharge,
    IReadOnlyList<StorefrontCategoryResponse> Categories,
    IReadOnlyList<StorefrontItemResponse> Items,
    IReadOnlyList<StorefrontPartResponse> Parts)
{
    internal static StorefrontMenuResponse From(
        string restaurantName, string currency, Store store, StoreOrderingSettings ordering, StoreSurcharge? surcharge, ResolvedMenu menu, MediaUrls media) => new(
        restaurantName,
        new StorefrontStoreResponse(store.Slug, store.Name, store.TimeZone, menu.IsOpen, menu.OpensAtUtc),
        [.. Enum.GetValues<OrderType>().Where(type => ordering.Accepts(OrderSource.Web, type, isScheduled: false))],
        currency,
        store.TaxMarket.PricesIncludeTax(),
        surcharge is null ? null : new(surcharge.Name, surcharge.Percent),
        [.. menu.Categories.Select(row => new StorefrontCategoryResponse(row.Category.Id, row.Category.Name, [.. row.Items.Select(item => item.Item.Id)]))],
        [
            .. menu.Categories.SelectMany(category => category.Items).DistinctBy(item => item.Item.Id)
                .Select(item => StorefrontItemResponse.From(item, media)),
        ],
        [
            .. menu.Categories.SelectMany(category => category.Items).SelectMany(item => item.Groups).SelectMany(group => group.Options)
                .Select(option => option.Part).OfType<ResolvedItem>().DistinctBy(part => part.Item.Id)
                .Select(StorefrontPartResponse.From),
        ]);
}

/// <summary>A day or holiday surcharge while it applies.</summary>
/// <param name="Name">What the store calls it.</param>
/// <param name="Percent">What it adds to the items, in percent.</param>
public sealed record StorefrontSurchargeResponse(string Name, decimal Percent);

/// <summary>A section of the menu.</summary>
/// <param name="Id">The category's id.</param>
/// <param name="Name">Its name.</param>
/// <param name="ItemIds">The items in it, in order.</param>
public sealed record StorefrontCategoryResponse(Guid Id, string Name, IReadOnlyList<Guid> ItemIds);

/// <summary>Something the store sells.</summary>
/// <param name="Id">The item's id.</param>
/// <param name="Kind">Whether it is a combo, whose choices can be items with choices of their own.</param>
/// <param name="Name">Its name.</param>
/// <param name="Description">What it is; null for none.</param>
/// <param name="Price">The store's price before modifiers.</param>
/// <param name="DietaryTags">What it suits or warns about.</param>
/// <param name="Image">What it looks like; null for none.</param>
/// <param name="IsSoldOut">Whether it can't be ordered now, also when a choice it requires has too few options left.</param>
/// <param name="ModifierGroups">The choices it offers, in order.</param>
/// <param name="MealComboId">The combo to offer instead, one of the items; null when there is none to be had with this item now.</param>
public sealed record StorefrontItemResponse(
    Guid Id,
    MenuItemKind Kind,
    string Name,
    string? Description,
    Money Price,
    IReadOnlyList<DietaryTag> DietaryTags,
    StorefrontImageResponse? Image,
    bool IsSoldOut,
    IReadOnlyList<StorefrontModifierGroupResponse> ModifierGroups,
    Guid? MealComboId)
{
    internal static StorefrontItemResponse From(ResolvedItem row, MediaUrls media) => new(
        row.Item.Id,
        row.Item.Kind,
        row.Item.Name,
        row.Item.Description,
        row.Price,
        row.Item.DietaryTags,
        media.Of(row.Item, row.Image) is { } image ? new StorefrontImageResponse(image.Small, image.Large) : null,
        row.IsSoldOut,
        [.. row.Groups.Select(StorefrontModifierGroupResponse.From)],
        row.MealId);
}

/// <summary>An item's picture in two sizes.</summary>
/// <param name="Small">The one for lists.</param>
/// <param name="Large">The one to look at.</param>
public sealed record StorefrontImageResponse(ImageFileResponse Small, ImageFileResponse Large);

/// <summary>A choice to make on an item.</summary>
/// <param name="Id">The group's id. Items can share a group, with other limits.</param>
/// <param name="Name">What to call it.</param>
/// <param name="MinSelections">The fewest options to choose on this item.</param>
/// <param name="MaxSelections">The most options to choose on this item; null for any number.</param>
/// <param name="FreeSelections">How many choices are free before options add their price.</param>
/// <param name="Options">The options, in order.</param>
public sealed record StorefrontModifierGroupResponse(
    Guid Id, string Name, int MinSelections, int? MaxSelections, int FreeSelections, IReadOnlyList<StorefrontModifierOptionResponse> Options)
{
    internal static StorefrontModifierGroupResponse From(ResolvedGroup row) => new(
        row.Group.Id,
        row.Group.Name,
        row.MinSelections,
        row.MaxSelections,
        row.Group.FreeSelections,
        [
            .. row.Options.Select(option => new StorefrontModifierOptionResponse(
                option.Option.Id,
                option.Option.Name,
                option.PriceDelta,
                option.Option.IsDefault && !option.IsSoldOut,
                option.IsSoldOut,
                option.Part?.Item.Id)),
        ]);
}

/// <summary>One thing to choose.</summary>
/// <param name="Id">The option's id.</param>
/// <param name="Name">Its name.</param>
/// <param name="PriceDelta">What it adds to the item's price at this store.</param>
/// <param name="IsDefault">Whether it starts chosen; never when it is sold out.</param>
/// <param name="IsSoldOut">Whether it can't be chosen now.</param>
/// <param name="PartId">The item it stands for in a combo, one of the menu's parts; null for a plain choice.</param>
public sealed record StorefrontModifierOptionResponse(Guid Id, string Name, Money PriceDelta, bool IsDefault, bool IsSoldOut, Guid? PartId);

/// <summary>An item as a part of a combo. Its own price isn't added; what its choices add is.</summary>
/// <param name="MenuItemId">The item. It need not be on the menu by itself.</param>
/// <param name="DietaryTags">What it suits or warns about.</param>
/// <param name="ModifierGroups">The choices it offers, in order. None of their options stands for an item.</param>
public sealed record StorefrontPartResponse(
    Guid MenuItemId, IReadOnlyList<DietaryTag> DietaryTags, IReadOnlyList<StorefrontModifierGroupResponse> ModifierGroups)
{
    internal static StorefrontPartResponse From(ResolvedItem item) =>
        new(item.Item.Id, item.Item.DietaryTags, [.. item.Groups.Select(StorefrontModifierGroupResponse.From)]);
}
