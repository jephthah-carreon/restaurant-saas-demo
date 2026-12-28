using Demo.Features.Taxes;
using Demo.Platform.Menus;
using Demo.Platform.Monetary;

namespace Demo.Features.Ordering;

/// <summary>Why a line can't be ordered.</summary>
public enum LineProblem
{
    /// <summary>The store doesn't sell it, or no longer does.</summary>
    NotOnMenu,

    SoldOut,

    /// <summary>A choice isn't one the item offers, or no longer is.</summary>
    ChoiceNotOffered,

    ChoiceSoldOut,

    /// <summary>A group has too few or too many choices.</summary>
    WrongChoices,
}

/// <summary>Why the order as a whole can't be placed.</summary>
public enum OrderProblem
{
    StoreClosed,

    /// <summary>The store doesn't take this type of order.</summary>
    OrderTypeOff,

    /// <summary>The items add up to more than one order can have.</summary>
    CartTooLarge,

    /// <summary>The store takes no tips, or this isn't one of its tip choices.</summary>
    TipNotOffered,

    /// <summary>The promo code can't be used; <see cref="PricedPromo.Problem"/> says why.</summary>
    PromoCodeNotUsable,
}

/// <summary>Why a promo code can't be used.</summary>
public enum PromoProblem
{
    /// <summary>The restaurant has no such code, or no longer does.</summary>
    NotFound,

    NotStarted,
    Ended,

    /// <summary>As many orders used it as can.</summary>
    UsedUp,

    /// <summary>The items come to less than it asks for.</summary>
    BelowMinimum,
}

/// <summary>A cart at the store's prices. Lines with a problem are in it, and not in its amounts.</summary>
/// <param name="PricesIncludeTax">Whether the tax is inside the amounts, not on top of them.</param>
/// <param name="Lines">The cart's lines, in order.</param>
/// <param name="Subtotal">The lines added up.</param>
/// <param name="Promo">The promo code entered, and what it takes off the items; <see langword="null"/> without one.</param>
/// <param name="DeliveryFee">What the store charges to deliver; <see langword="null"/> for other types of order.</param>
/// <param name="Surcharge">The store's surcharge for the day; <see langword="null"/> when none applies.</param>
/// <param name="Tip">The tip, never taxed.</param>
/// <param name="Tax">Every tax added up.</param>
/// <param name="Total">What the customer pays.</param>
/// <param name="Taxes">Each tax by itself.</param>
/// <param name="DeliveryFeeTaxes">The delivery fee's share of each of <paramref name="Taxes"/>, in their order; empty without a fee.</param>
/// <param name="Problems">What stops the order as a whole.</param>
public sealed record PricedOrder(
    bool PricesIncludeTax,
    IReadOnlyList<PricedLine> Lines,
    Money Subtotal,
    PricedPromo? Promo,
    Money? DeliveryFee,
    PricedSurcharge? Surcharge,
    Money Tip,
    Money Tax,
    Money Total,
    IReadOnlyList<TaxCharge> Taxes,
    IReadOnlyList<TaxShare> DeliveryFeeTaxes,
    IReadOnlyList<OrderProblem> Problems)
{
    public bool CanBePlaced => Problems.Count == 0 && Lines.All(line => line.Problem is null);
}

/// <param name="PromoCodeId">The code; <see langword="null"/> when the restaurant has none like it.</param>
/// <param name="Code">The restaurant's code, or what was entered when it has none like it.</param>
/// <param name="Discount">What it takes off; zero when it can't be used.</param>
/// <param name="Minimum">What the items must come to; <see langword="null"/> when it asks for nothing.</param>
/// <param name="Problem">Why it can't be used; <see langword="null"/> when it can.</param>
public sealed record PricedPromo(Guid? PromoCodeId, string Code, Money Discount, Money? Minimum, PromoProblem? Problem);

/// <param name="Name">What the store calls it, with its percent.</param>
/// <param name="Percent">What it takes of the items after their discounts.</param>
/// <param name="Amount">What it adds.</param>
/// <param name="Taxes">Its share of each of the order's taxes, in their order.</param>
public sealed record PricedSurcharge(string Name, decimal Percent, Money Amount, IReadOnlyList<TaxShare> Taxes);

/// <param name="MenuItemId">The item asked for.</param>
/// <param name="Name">Its name; <see langword="null"/> when it isn't on the menu.</param>
/// <param name="Quantity">How many.</param>
/// <param name="Options">The choices the store offers, in menu order. The choices that are items are in <see cref="Parts"/>.</param>
/// <param name="UnitPrice">One with its choices and without its parts, which have the price of a combo; zero when the line has a problem.</param>
/// <param name="Total">All of them, without the parts.</param>
/// <param name="Discount">Its share of the order's discount.</param>
/// <param name="Taxes">Its share of each of the order's taxes, in their order; empty when the line has a problem.</param>
/// <param name="Problem">Why it can't be ordered; <see langword="null"/> when it can.</param>
public sealed record PricedLine(
    Guid MenuItemId,
    string? Name,
    int Quantity,
    IReadOnlyList<PricedOption> Options,
    Money UnitPrice,
    Money Total,
    Money Discount,
    IReadOnlyList<TaxShare> Taxes,
    LineProblem? Problem)
{
    /// <summary>Whether it is sold as a combo.</summary>
    public MenuItemKind Kind { get; init; }

    /// <summary>What a combo is made of, in menu order; as many of each as there are combos.</summary>
    public IReadOnlyList<PricedPart> Parts { get; init; } = [];

    /// <summary>One with its choices and parts: what the customer sees.</summary>
    public Money WholeUnitPrice => Parts.Aggregate(UnitPrice, (sum, part) => sum + part.Line.UnitPrice);

    public Money WholeTotal => Parts.Aggregate(Total, (sum, part) => sum + part.Line.Total);

    /// <summary>Which of the order's taxed amounts are the line's own.</summary>
    internal Range Taxed { get; init; }
}

/// <summary>An item sold as a part of a combo.</summary>
/// <param name="ModifierOptionId">The combo's option that stands for it.</param>
/// <param name="Price">What choosing it adds to one combo; zero when it is one of the group's free choices.</param>
/// <param name="IsSoldOut">Whether it is sold out, which stops the combo.</param>
/// <param name="Line">The item with its own choices, and its share of the combo's price.</param>
public sealed record PricedPart(Guid ModifierOptionId, Money Price, bool IsSoldOut, PricedLine Line);

/// <param name="ModifierOptionId">The option.</param>
/// <param name="Name">Its name.</param>
/// <param name="Price">What it adds to one item; zero when it is one of the group's free choices.</param>
/// <param name="IsSoldOut">Whether it is sold out, which stops the line.</param>
public sealed record PricedOption(Guid ModifierOptionId, string Name, Money Price, bool IsSoldOut);
