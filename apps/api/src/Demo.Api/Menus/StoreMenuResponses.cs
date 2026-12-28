using Demo.Api.Concurrency;
using Demo.Platform.Menus;
using Demo.Platform.Monetary;

namespace Demo.Api.Menus;

/// <summary>The shared menu as one store sells it, and whether you can change that.</summary>
/// <param name="StoreId">The store.</param>
/// <param name="StoreName">Its name.</param>
/// <param name="Currency">The currency of every price.</param>
/// <param name="CanChange">Whether you can change the store's prices, hiding and sold-out marks.</param>
/// <param name="ReadOnlyReason">Why you can't, to show beside it; null when you can.</param>
/// <param name="Items">Every item, by name.</param>
/// <param name="Options">Every modifier option, by its group's name and then in order.</param>
/// <param name="Lacking">The items customers can't order because a choice they need has too few options left.</param>
public sealed record StoreMenuResponse(
    Guid StoreId,
    string StoreName,
    string Currency,
    bool CanChange,
    string? ReadOnlyReason,
    IReadOnlyList<StoreMenuItemResponse> Items,
    IReadOnlyList<StoreModifierOptionResponse> Options,
    IReadOnlyList<LackingItemResponse> Lacking);

/// <summary>An item on the store's menu with too little left to choose from.</summary>
/// <param name="MenuItemId">The item.</param>
/// <param name="ModifierGroupNames">The groups with too few options left, in the item's order.</param>
public sealed record LackingItemResponse(Guid MenuItemId, IReadOnlyList<string> ModifierGroupNames);

/// <summary>A menu item at one store.</summary>
/// <param name="MenuItemId">The item.</param>
/// <param name="Name">Its name.</param>
/// <param name="BasePrice">The price at stores without their own.</param>
/// <param name="Price">The store's own price; null uses the base price.</param>
/// <param name="IsHidden">The store doesn't offer it.</param>
/// <param name="SortOrder">Its place in each of its categories at this store; null uses the shared place.</param>
/// <param name="SoldOut">Set while the store has run out of it; null when it is in stock.</param>
/// <param name="Etag">The version to send in If-Match when changing the price, hiding or place.</param>
public sealed record StoreMenuItemResponse(
    Guid MenuItemId, string Name, Money BasePrice, Money? Price, bool IsHidden, int? SortOrder, SoldOutResponse? SoldOut, string Etag)
{
    internal static StoreMenuItemResponse From(MenuItem item, StoreMenuItem? saved, SoldOutResponse? soldOut, string currency) => new(
        item.Id,
        item.Name,
        new Money(item.BasePrice, currency),
        saved?.Price is { } price ? new Money(price, currency) : null,
        saved?.IsHidden ?? false,
        saved?.SortOrder,
        soldOut,
        ETags.For(saved?.RowVersion ?? StoreMenuEndpoints.NeverSaved));
}

/// <summary>A modifier option at one store.</summary>
/// <param name="ModifierOptionId">The option.</param>
/// <param name="ModifierGroupId">The group it is in.</param>
/// <param name="ModifierGroupName">The group's name.</param>
/// <param name="Name">The option's name.</param>
/// <param name="LinkedMenuItemId">The item it stands for in a combo; one that isn't in items was archived. The option can't be had while the store hides that item or is out of it. Null for a plain choice.</param>
/// <param name="BasePriceDelta">What it adds at stores without their own price for it.</param>
/// <param name="PriceDelta">What it adds at this store; null uses the base.</param>
/// <param name="IsHidden">The store doesn't offer it.</param>
/// <param name="SoldOut">Set while the store has run out of it; null when it is in stock.</param>
/// <param name="Etag">The version to send in If-Match when changing the price or hiding.</param>
public sealed record StoreModifierOptionResponse(
    Guid ModifierOptionId,
    Guid ModifierGroupId,
    string ModifierGroupName,
    string Name,
    Guid? LinkedMenuItemId,
    Money BasePriceDelta,
    Money? PriceDelta,
    bool IsHidden,
    SoldOutResponse? SoldOut,
    string Etag)
{
    internal static StoreModifierOptionResponse From(
        ModifierOption option, string groupName, StoreModifierOption? saved, SoldOutResponse? soldOut, string currency) => new(
        option.Id,
        option.ModifierGroupId,
        groupName,
        option.Name,
        option.LinkedMenuItemId,
        new Money(option.PriceDelta, currency),
        saved?.PriceDelta is { } priceDelta ? new Money(priceDelta, currency) : null,
        saved?.IsHidden ?? false,
        soldOut,
        ETags.For(saved?.RowVersion ?? StoreMenuEndpoints.NeverSaved));
}

/// <summary>That a store has run out of something.</summary>
/// <param name="Until">When it is back in stock by itself; null when someone has to say so.</param>
/// <param name="SetBy">The name of the member who marked it; null for platform support.</param>
public sealed record SoldOutResponse(DateTimeOffset? Until, string? SetBy)
{
    internal static SoldOutResponse From(StoreSoldOut row, string? setBy) =>
        new(row.UntilUtc is { } until ? new DateTimeOffset(until, TimeSpan.Zero) : null, setBy);
}

/// <summary>What a store changes about an item. Send all of it; an empty price or place goes back to the shared menu's.</summary>
public sealed record StoreMenuItemRequest
{
    /// <summary>The store's own price, from 0 to 10,000; null uses the base price.</summary>
    public Money? Price { get; init; }

    /// <summary>Whether the store hides the item. Required.</summary>
    public bool? IsHidden { get; init; }

    /// <summary>The item's place in each of its categories at this store, from 0 to 1000, lowest first; null uses the shared place.</summary>
    public int? SortOrder { get; init; }
}

/// <summary>What a store changes about a modifier option. Send all of it; an empty price goes back to the shared menu's.</summary>
public sealed record StoreModifierOptionRequest
{
    /// <summary>What the option adds at this store, from 0 to 10,000; null uses the base.</summary>
    public Money? PriceDelta { get; init; }

    /// <summary>Whether the store hides the option. Required.</summary>
    public bool? IsHidden { get; init; }
}

/// <summary>That something is sold out.</summary>
public sealed record SoldOutRequest
{
    public const int MaxHours = 7 * 24;

    /// <summary>How many hours from now it is back in stock by itself, 1 to 168; null until someone says so.</summary>
    /// <remarks>Not a time, since the clock of the device that sends it can be wrong.</remarks>
    public int? ForHours { get; init; }
}
