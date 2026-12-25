using Demo.Platform.Menus;
using Demo.Platform.Monetary;

namespace Demo.Features.Menus;

/// <summary>Where a customer orders.</summary>
public enum MenuChannel
{
    Web,
    Pos,
    Kiosk,
}

/// <summary>What one store sells at one moment: nothing hidden or archived is in it.</summary>
/// <param name="IsOpen">Whether the store is open at that moment.</param>
/// <param name="OpensAtUtc">When a closed store opens next; <see langword="null"/> when it is open or has no hours.</param>
/// <param name="Categories">The categories that have something in them, in menu order.</param>
public sealed record ResolvedMenu(bool IsOpen, DateTime? OpensAtUtc, IReadOnlyList<ResolvedCategory> Categories);

/// <summary>A section of the menu, with its items in the store's order.</summary>
public sealed record ResolvedCategory(Category Category, IReadOnlyList<ResolvedItem> Items);

/// <summary>An item as the store sells it.</summary>
/// <param name="Item">The shared item.</param>
/// <param name="Price">The store's price before modifiers.</param>
/// <param name="Image">Its uploaded photo, if any.</param>
/// <param name="IsSoldOut">It can't be ordered: someone marked it sold out, or a required group has too few options left.</param>
/// <param name="Groups">The choices it offers, in order.</param>
public sealed record ResolvedItem(MenuItem Item, Money Price, MenuImage? Image, bool IsSoldOut, IReadOnlyList<ResolvedGroup> Groups)
{
    /// <summary>The combo to offer with it: on the menu, and to be had with this item now (D14.2). <see langword="null"/> for none.</summary>
    public Guid? MealId { get; init; }

    /// <summary>The groups with fewer options left than a customer must choose, so the item can't be ordered.</summary>
    public IReadOnlyList<ModifierGroup> Lacking { get; init; } = [];
}

/// <summary>A modifier group on one item.</summary>
/// <param name="Group">The shared group.</param>
/// <param name="MinSelections">The fewest options to choose on this item.</param>
/// <param name="MaxSelections">The most options to choose on this item; <see langword="null"/> for any number.</param>
/// <param name="Options">The options the store offers, in order.</param>
public sealed record ResolvedGroup(ModifierGroup Group, int MinSelections, int? MaxSelections, IReadOnlyList<ResolvedOption> Options);

/// <summary>One thing to choose.</summary>
/// <param name="Option">The shared option.</param>
/// <param name="PriceDelta">What it adds to the item's price at the store.</param>
/// <param name="IsSoldOut">Whether it can't be chosen, also because the item it stands for is sold out.</param>
public sealed record ResolvedOption(ModifierOption Option, Money PriceDelta, bool IsSoldOut)
{
    /// <summary>The item this option of a combo stands for, as the store sells it; <see langword="null"/> for a plain choice.</summary>
    public ResolvedItem? Part { get; init; }
}
