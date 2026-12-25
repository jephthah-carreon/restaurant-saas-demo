using System.Collections.ObjectModel;
using Demo.Platform.Monetary;
using Demo.Platform.Ordering;

namespace Demo.Features.Ordering;

/// <summary>What a customer wants to order. Its prices come from the store, never from here.</summary>
public sealed record Cart(OrderSource Source, OrderType Type, IReadOnlyList<CartLine> Lines, CartTip? Tip)
{
    public const int MaxLines = 20;

    /// <summary>When it is to be picked up; <see langword="null"/> for as soon as possible.</summary>
    public DateTime? PickupAtUtc { get; init; }

    /// <summary>The promo code they entered, as typed; <see langword="null"/> for none.</summary>
    public string? PromoCode { get; init; }

    /// <summary>The most a cart can hold before delivery, tip and tax (D21.2).</summary>
    public static Money MaxSubtotal(string currency) => new(currency == "USD" ? 500 : 750, currency);
}

/// <summary>A promo code as a customer entered it, looked up at one moment.</summary>
/// <param name="Text">What they typed.</param>
/// <param name="Code">The restaurant's code; <see langword="null"/> when it has none like it.</param>
/// <param name="Problem">Why it can't be used, whatever the cart holds; <see langword="null"/> when nothing stops it.</param>
public sealed record EnteredPromo(string Text, PromoCode? Code, PromoProblem? Problem);

/// <summary>An item with its choices.</summary>
public sealed record CartLine(Guid MenuItemId, int Quantity, IReadOnlyList<Guid> OptionIds)
{
    public const int MaxQuantity = 50;

    public const int MaxOptions = 100;

    /// <summary>For a combo: what was chosen for the items its options stand for, by option.</summary>
    public IReadOnlyDictionary<Guid, IReadOnlyList<Guid>> PartOptionIds { get; init; } = ReadOnlyDictionary<Guid, IReadOnlyList<Guid>>.Empty;
}

/// <summary>One of the store's tip choices, or an amount of the customer's own.</summary>
public sealed record CartTip(int? Percent, Money? Amount)
{
    /// <summary>The highest tip of one's own, in major units.</summary>
    public const decimal MaxAmount = 100;
}
