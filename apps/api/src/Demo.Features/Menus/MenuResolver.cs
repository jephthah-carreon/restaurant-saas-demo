using Demo.Data;
using Demo.Platform.Menus;
using Demo.Platform.Monetary;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Demo.Features.Menus;

/// <summary>
/// The one place that works out what a store sells (D9.3): the shared menu with the store's own prices, places and hidden
/// rows, what is sold out, and its hours. The menu page shows it and orders are checked against it.
/// </summary>
public sealed class MenuResolver(DemoDbContext db)
{
    /// <summary>The menu at <paramref name="utc"/>. Every channel sells the same one so far (D9.3).</summary>
    public async Task<ResolvedMenu> ResolveAsync(Store store, string currency, MenuChannel channel, DateTime utc, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        var storeId = store.Id;
        return Resolve(
            new MenuRows(
                store,
                currency,
                await db.Categories.AsNoTracking().ToListAsync(cancellationToken),
                await db.CategoryItems.AsNoTracking().ToListAsync(cancellationToken),
                await db.MenuItems.AsNoTracking().ToListAsync(cancellationToken),
                await db.MenuImages.AsNoTracking().Where(image => image.UnusedSinceUtc == null).ToListAsync(cancellationToken),
                await db.MenuItemModifierGroups.AsNoTracking().ToListAsync(cancellationToken),
                await db.ModifierGroups.AsNoTracking().ToListAsync(cancellationToken),
                await db.ModifierOptions.AsNoTracking().ToListAsync(cancellationToken),
                await db.StoreMenuItems.AsNoTracking().Where(row => row.StoreId == storeId).ToListAsync(cancellationToken),
                await db.StoreModifierOptions.AsNoTracking().Where(row => row.StoreId == storeId).ToListAsync(cancellationToken),
                await db.StoreSoldOuts.AsNoTracking().Where(row => row.StoreId == storeId).ToListAsync(cancellationToken),
                await db.StoreOpeningPeriods.AsNoTracking().Where(row => row.StoreId == storeId).ToListAsync(cancellationToken)),
            utc);
    }

    /// <summary>The menu these rows make at <paramref name="utc"/>.</summary>
    public static ResolvedMenu Resolve(MenuRows rows, DateTime utc)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var soldOut = rows.SoldOut.Where(row => row.IsSoldOutAt(utc)).Select(row => row.MenuItemId ?? row.ModifierOptionId).ToHashSet();
        var storeItems = rows.StoreItems.ToDictionary(row => row.MenuItemId);
        var items = ResolveItems(rows, storeItems, soldOut);
        var categoryItems = rows.CategoryItems.ToLookup(link => link.CategoryId);

        return new(
            OpeningHours.IsOpenAt(rows.Hours, rows.Store.TimeZone, utc),
            OpeningHours.NextOpening(rows.Hours, rows.Store.TimeZone, utc),
            [
                .. rows.Categories
                    .OrderBy(category => category.SortOrder).ThenBy(category => category.Id)
                    .Select(category => new ResolvedCategory(category,
                    [
                        .. categoryItems[category.Id]
                            .Where(link => items.ContainsKey(link.MenuItemId))
                            .OrderBy(link => storeItems.GetValueOrDefault(link.MenuItemId)?.SortOrder ?? link.SortOrder)
                            .ThenBy(link => link.SortOrder)
                            .ThenBy(link => link.MenuItemId)
                            .Select(link => WithMeal(items[link.MenuItemId])),
                    ]))
                    .Where(category => category.Items.Count > 0),
            ]);

        ResolvedItem WithMeal(ResolvedItem item) =>
            item.Item.MealUpgradeComboId is { } mealId
            && items.TryGetValue(mealId, out var meal)
            && !meal.IsSoldOut
            && rows.Categories.Any(category => categoryItems[category.Id].Any(link => link.MenuItemId == mealId))
            && meal.Groups.Any(group => group.Options.Any(option => !option.IsSoldOut && option.Part?.Item.Id == item.Item.Id))
                ? item with { MealId = mealId }
                : item;
    }

    private static Dictionary<Guid, ResolvedItem> ResolveItems(MenuRows rows, Dictionary<Guid, StoreMenuItem> storeItems, HashSet<Guid?> soldOut)
    {
        var images = rows.Images.ToDictionary(image => image.Id);
        var groups = rows.Groups.ToDictionary(group => group.Id);
        var options = ResolveOptions(rows, soldOut);
        var links = rows.GroupLinks.Where(link => groups.ContainsKey(link.ModifierGroupId)).ToLookup(link => link.MenuItemId);

        var offered = rows.Items.Where(item => storeItems.GetValueOrDefault(item.Id)?.IsHidden != true).ToLookup(item => item.Kind);
        var items = offered[MenuItemKind.Standard].ToDictionary(item => item.Id, item => Resolved(item, option => option));

        // Combos come last: their parts are the items above.
        foreach (var combo in offered[MenuItemKind.Combo].ToList())
        {
            items.Add(combo.Id, Resolved(combo, WithPart));
        }

        return items;

        ResolvedItem Resolved(MenuItem item, Func<ResolvedOption, ResolvedOption?> offer)
        {
            List<ResolvedGroup> choices =
            [
                .. links[item.Id]
                    .OrderBy(link => link.SortOrder).ThenBy(link => link.ModifierGroupId)
                    .Select(link =>
                    {
                        var group = groups[link.ModifierGroupId];
                        return new ResolvedGroup(
                            group,
                            link.MinSelections ?? group.MinSelections,
                            link.MaxSelections ?? group.MaxSelections,
                            [.. options[group.Id].Select(offer).OfType<ResolvedOption>()]);
                    }),
            ];
            var lacking = choices.FindAll(LacksOptions);
            return new ResolvedItem(
                item,
                new Money(storeItems.GetValueOrDefault(item.Id)?.Price ?? item.BasePrice, rows.Currency),
                item.ImageId is { } imageId ? images.GetValueOrDefault(imageId) : null,
                soldOut.Contains(item.Id) || lacking.Count > 0,
                choices.FindAll(group => group.Options.Count > 0))
            {
                Lacking = lacking.ConvertAll(group => group.Group),
            };
        }

        ResolvedOption? WithPart(ResolvedOption option) =>
            option.Option.LinkedMenuItemId is not { } linked ? option
            : items.TryGetValue(linked, out var part) && part.Item.Kind == MenuItemKind.Standard
                ? option with { Part = part, IsSoldOut = option.IsSoldOut || part.IsSoldOut }
            : null;
    }

    private static ILookup<Guid, ResolvedOption> ResolveOptions(MenuRows rows, HashSet<Guid?> soldOut)
    {
        var storeOptions = rows.StoreOptions.ToDictionary(row => row.ModifierOptionId);
        return rows.Options
            .Where(option => storeOptions.GetValueOrDefault(option.Id)?.IsHidden != true)
            .OrderBy(option => option.SortOrder).ThenBy(option => option.Id)
            .ToLookup(option => option.ModifierGroupId, option => new ResolvedOption(
                option,
                new Money(storeOptions.GetValueOrDefault(option.Id)?.PriceDelta ?? option.PriceDelta, rows.Currency),
                soldOut.Contains(option.Id)));
    }

    /// <summary>Whether the options left can't meet the group's minimum, so nobody could finish choosing.</summary>
    private static bool LacksOptions(ResolvedGroup group) => group.Options.Count(option => !option.IsSoldOut) < group.MinSelections;
}

/// <summary>The rows a store's menu is made of: the restaurant's unarchived ones, and the store's own.</summary>
public sealed record MenuRows(
    Store Store,
    string Currency,
    IReadOnlyList<Category> Categories,
    IReadOnlyList<CategoryItem> CategoryItems,
    IReadOnlyList<MenuItem> Items,
    IReadOnlyList<MenuImage> Images,
    IReadOnlyList<MenuItemModifierGroup> GroupLinks,
    IReadOnlyList<ModifierGroup> Groups,
    IReadOnlyList<ModifierOption> Options,
    IReadOnlyList<StoreMenuItem> StoreItems,
    IReadOnlyList<StoreModifierOption> StoreOptions,
    IReadOnlyList<StoreSoldOut> SoldOut,
    IReadOnlyList<StoreOpeningPeriod> Hours);
