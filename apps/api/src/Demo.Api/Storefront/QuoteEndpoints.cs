using System.ComponentModel.DataAnnotations;
using Demo.Api.Access;
using Demo.Api.Errors;
using Demo.Api.RateLimiting;
using Demo.Data;
using Demo.Features.Menus;
using Demo.Features.Ordering;
using Demo.Platform.Monetary;
using Demo.Platform.Ordering;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Storefront;

/// <summary>Prices a cart for anyone, and creates nothing (D10.3).</summary>
internal static class QuoteEndpoints
{
    public static void Map(RouteGroupBuilder storefront) =>
        storefront.MapGroup("/quote").WithTags("Checkout").MapPost("/", QuoteAsync)
            .AllowAnonymousAccess()
            .WithRateLimit(RateLimits.Quotes)
            .WithSummary("What a cart costs now")
            .WithDescription("Prices the cart at the store and creates nothing. A line that can't be ordered is named and left out of the amounts.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);

    private static async Task<Results<Ok<QuoteResponse>, ValidationProblem, ProblemHttpResult>> QuoteAsync(
        string storeSlug,
        QuoteRequest request,
        DemoDbContext db,
        StoreTermsReader reader,
        PromoCodeUses promos,
        OrderPricer pricer,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        if (await db.SellingStores().SingleOrDefaultAsync(store => store.Slug == storeSlug, cancellationToken) is not { } store)
        {
            return StorefrontStores.NotFound();
        }

        var (cart, errors) = request.Read();
        if (cart is null)
        {
            return ApiProblems.Validation(errors);
        }

        var utc = time.GetUtcNow().UtcDateTime;
        var terms = await reader.ReadAsync(store, MenuChannel.Web, utc, cancellationToken);
        if (cart.Tip?.Amount is { } tip && tip.Currency != terms.Currency)
        {
            return ApiProblems.Validation(CartRequest.WrongTip(terms.Currency));
        }

        var held = await promos.HeldByAsync(request.Replaces, request.Attempt, cancellationToken);
        var promo = await promos.FindAsync(store, terms, cart.PromoCode, utc, held, cancellationToken);
        return TypedResults.Ok(QuoteResponse.From(await pricer.PriceAsync(terms, cart, promo, cancellationToken), terms));
    }
}

/// <summary>A cart to price.</summary>
public sealed record QuoteRequest : CartRequest
{
    /// <summary>The token of an unpaid order that the cart will take the place of, so its use of the promo code can be used again.</summary>
    [MaxLength(100)]
    public string? Replaces { get; init; }

    /// <summary>The Idempotency-Key of an order that was sent and never answered: it may be placed and hold the code's use.</summary>
    public Guid? Attempt { get; init; }
}

/// <summary>What a customer wants to order. Prices aren't part of it.</summary>
public record CartRequest
{
    /// <summary>How the customer gets the food. Required.</summary>
    public OrderType? OrderType { get; init; }

    /// <summary>1 to 20 lines. Required.</summary>
    public IReadOnlyList<CartLineRequest?>? Lines { get; init; }

    /// <summary>A tip; null for none.</summary>
    public CartTipRequest? Tip { get; init; }

    /// <summary>A promo code, in any case; null for none. One that can't be used stops the order, and the quote says why.</summary>
    public string? PromoCode { get; init; }

    /// <summary>What a tip that is out of range, or in another currency, is answered with.</summary>
    internal static Dictionary<string, string[]> WrongTip(string currency) => new()
    {
        [$"{nameof(Tip)}.{nameof(CartTipRequest.Amount)}"] = [$"Enter a tip from 0 to {CartTip.MaxAmount:0} in {currency}."],
    };

    /// <summary>The cart, or what is wrong with the request by field.</summary>
    internal (Cart? Cart, Dictionary<string, string[]> Errors) Read()
    {
        var errors = new Dictionary<string, string[]>();
        if (OrderType is not { } type || !Enum.IsDefined(type))
        {
            errors[nameof(OrderType)] = ["Choose pickup, delivery or dine-in."];
        }

        if (Lines is not { Count: >= 1 and <= Cart.MaxLines })
        {
            errors[nameof(Lines)] = [$"Send from 1 to {Cart.MaxLines} lines."];
            return (null, errors);
        }

        foreach (var (index, line) in Lines.Index())
        {
            var field = $"{nameof(Lines)}[{index}]";
            if (line?.MenuItemId is null)
            {
                errors[$"{field}.{nameof(line.MenuItemId)}"] = ["Send the item's id."];
                continue;
            }

            if (line.Quantity is not (>= 1 and <= CartLine.MaxQuantity))
            {
                errors[$"{field}.{nameof(line.Quantity)}"] = [$"Choose from 1 to {CartLine.MaxQuantity}."];
            }

            if (line.OptionIds is { Count: > CartLine.MaxOptions })
            {
                errors[$"{field}.{nameof(line.OptionIds)}"] = [$"Send up to {CartLine.MaxOptions} choices."];
            }
            else if (line.OptionIds is { } options && options.Distinct().Count() != options.Count)
            {
                errors[$"{field}.{nameof(line.OptionIds)}"] = ["Send each choice once."];
            }

            if (line.Parts is { } parts && PartsProblem(parts) is { } problem)
            {
                errors[$"{field}.{nameof(line.Parts)}"] = [problem];
            }
        }

        if (Tip is { Percent: not null, Amount: not null })
        {
            errors[nameof(Tip)] = ["Send a percentage or an amount, not both."];
        }
        else if (Tip?.Amount is { Amount: < 0 or > CartTip.MaxAmount } amount)
        {
            errors = errors.Concat(WrongTip(amount.Currency)).ToDictionary();
        }

        var promoCode = string.IsNullOrWhiteSpace(PromoCode) ? null : PromoCode.Trim();
        if (promoCode is { Length: > OrderDiscount.MaxCodeLength })
        {
            errors[nameof(PromoCode)] = [$"A code has up to {OrderDiscount.MaxCodeLength} characters."];
        }

        return errors.Count > 0
            ? (null, errors)
            : (new Cart(
                OrderSource.Web,
                OrderType!.Value,
                [.. Lines.Select(line => new CartLine(line!.MenuItemId!.Value, line.Quantity!.Value, line.OptionIds ?? [])
                {
                    PartOptionIds = (line.Parts ?? []).ToDictionary(part => part!.OptionId!.Value, part => part!.OptionIds ?? []),
                })],
                Tip is null ? null : new CartTip(Tip.Percent, Tip.Amount))
            {
                PromoCode = promoCode,
            }, errors);
    }

    private static string? PartsProblem(IReadOnlyList<CartPartRequest?> parts)
    {
        if (parts.Count > CartLine.MaxOptions || parts.Sum(part => part?.OptionIds?.Count ?? 0) > CartLine.MaxOptions)
        {
            return $"Send up to {CartLine.MaxOptions} parts, with up to {CartLine.MaxOptions} choices together.";
        }

        return parts.Any(part => part?.OptionId is null) ? "Send the id of each part's option."
            : parts.DistinctBy(part => part!.OptionId).Count() != parts.Count ? "Send each part once."
            : parts.Any(part => part!.OptionIds is { } options && options.Distinct().Count() != options.Count) ? "Send each choice of a part once."
            : null;
    }
}

/// <summary>An item with its choices.</summary>
public sealed record CartLineRequest
{
    /// <summary>The item. Required.</summary>
    public Guid? MenuItemId { get; init; }

    /// <summary>How many, from 1 to 50. Required.</summary>
    public int? Quantity { get; init; }

    /// <summary>The options chosen, from all of the item's groups, up to 100.</summary>
    public IReadOnlyList<Guid>? OptionIds { get; init; }

    /// <summary>For a combo: the choices made for the items among its options. One without choices can be left out. Up to 100 parts, with up to 100 choices together.</summary>
    public IReadOnlyList<CartPartRequest?>? Parts { get; init; }
}

/// <summary>The choices made for an item in a combo.</summary>
public sealed record CartPartRequest
{
    /// <summary>The combo's option that stands for the item; it must be in the line's optionIds. Required.</summary>
    public Guid? OptionId { get; init; }

    /// <summary>The options chosen, from all of the item's own groups.</summary>
    public IReadOnlyList<Guid>? OptionIds { get; init; }
}

/// <summary>A tip: a percentage the store offers, or an amount.</summary>
public sealed record CartTipRequest
{
    /// <summary>One of the store's tip percentages.</summary>
    public int? Percent { get; init; }

    /// <summary>An amount of the customer's own, up to 100.00: 10000 in cents.</summary>
    public Money? Amount { get; init; }
}

/// <summary>What a cart costs now.</summary>
/// <param name="PricesIncludeTax">Whether the tax is inside the amounts, not on top of them.</param>
/// <param name="Lines">The cart's lines, in order.</param>
/// <param name="Subtotal">The lines that can be ordered, added up.</param>
/// <param name="Promo">The promo code entered and what it takes off the items; null without one.</param>
/// <param name="DeliveryFee">The delivery fee; null for other types of order.</param>
/// <param name="Surcharge">The store's surcharge today; null when none applies.</param>
/// <param name="Tip">The tip.</param>
/// <param name="Taxes">Each tax that applies.</param>
/// <param name="Tax">Every tax added up.</param>
/// <param name="Total">What the customer pays.</param>
/// <param name="Problems">What stops the order as a whole; a line's own problem is on the line.</param>
/// <param name="CanBePlaced">Whether nothing stops the order.</param>
/// <param name="TipPercentages">The tips the store offers; empty when it takes none.</param>
/// <param name="TakesPromoCodes">Whether the restaurant has promo codes to enter.</param>
public sealed record QuoteResponse(
    bool PricesIncludeTax,
    IReadOnlyList<QuoteLineResponse> Lines,
    Money Subtotal,
    QuotePromoResponse? Promo,
    Money? DeliveryFee,
    QuoteSurchargeResponse? Surcharge,
    Money Tip,
    IReadOnlyList<QuoteTaxResponse> Taxes,
    Money Tax,
    Money Total,
    IReadOnlyList<OrderProblem> Problems,
    bool CanBePlaced,
    IReadOnlyList<int> TipPercentages,
    bool TakesPromoCodes)
{
    internal static QuoteResponse From(PricedOrder order, StoreTerms terms) => new(
        order.PricesIncludeTax,
        [
            .. order.Lines.Select(line => new QuoteLineResponse(
                line.MenuItemId,
                line.Name,
                line.Quantity,
                QuoteOptionResponse.From(line.Options),
                [
                    .. line.Parts.Select(part => new QuotePartResponse(
                        part.ModifierOptionId, part.Line.MenuItemId, part.Line.Name!, part.Price, QuoteOptionResponse.From(part.Line.Options), part.IsSoldOut, part.Line.Problem)),
                ],
                line.WholeUnitPrice,
                line.WholeTotal,
                line.Problem)),
        ],
        order.Subtotal,
        order.Promo is { } promo ? new(promo.Code, promo.Discount, promo.Minimum, promo.Problem) : null,
        order.DeliveryFee,
        order.Surcharge is { } surcharge ? new(surcharge.Name, surcharge.Amount) : null,
        order.Tip,
        [.. order.Taxes.Where(tax => tax.Tax.Minor != 0).Select(tax => new QuoteTaxResponse(tax.Name, tax.Rate, tax.Tax))],
        order.Tax,
        order.Total,
        order.Problems,
        order.CanBePlaced,
        terms.Payments.TipsEnabled ? terms.Payments.TipPercentages : [],
        terms.TakesPromoCodes);
}

/// <summary>A promo code on the order.</summary>
/// <param name="Code">The code.</param>
/// <param name="Discount">What it takes off the items; zero when it can't be used.</param>
/// <param name="Minimum">What the items must come to; null when it asks for nothing.</param>
/// <param name="Problem">Why it can't be used; null when it can.</param>
public sealed record QuotePromoResponse(string Code, Money Discount, Money? Minimum, PromoProblem? Problem);

/// <summary>A day or holiday surcharge on the order.</summary>
/// <param name="Name">What receipts call it, with its percent.</param>
/// <param name="Amount">What it adds, before any tax on top.</param>
public sealed record QuoteSurchargeResponse(string Name, Money Amount);

/// <summary>A line of the cart at the store's prices.</summary>
/// <param name="MenuItemId">The item.</param>
/// <param name="Name">Its name; null when it isn't on the menu.</param>
/// <param name="Quantity">How many.</param>
/// <param name="Options">Its choices, in menu order. A combo's choices that are items are in parts.</param>
/// <param name="Parts">The items a combo is made of, in menu order; empty for any other item.</param>
/// <param name="UnitPrice">One with its choices and parts; zero when the line has a problem.</param>
/// <param name="Total">All of them; zero when the line has a problem.</param>
/// <param name="Problem">Why it can't be ordered; null when it can.</param>
public sealed record QuoteLineResponse(
    Guid MenuItemId,
    string? Name,
    int Quantity,
    IReadOnlyList<QuoteOptionResponse> Options,
    IReadOnlyList<QuotePartResponse> Parts,
    Money UnitPrice,
    Money Total,
    LineProblem? Problem);

/// <summary>An item in a combo.</summary>
/// <param name="OptionId">The combo's option that stands for it.</param>
/// <param name="MenuItemId">The item.</param>
/// <param name="Name">What the combo calls it.</param>
/// <param name="Price">What choosing it adds to one combo; zero when it is a free choice.</param>
/// <param name="Options">Its own choices, in menu order.</param>
/// <param name="IsSoldOut">Whether it is sold out, which stops the line.</param>
/// <param name="Problem">What is wrong with its own choices, which stops the line; null when nothing is.</param>
public sealed record QuotePartResponse(
    Guid OptionId, Guid MenuItemId, string Name, Money Price, IReadOnlyList<QuoteOptionResponse> Options, bool IsSoldOut, LineProblem? Problem);

/// <summary>A choice on a line.</summary>
/// <param name="Id">The option.</param>
/// <param name="Name">Its name.</param>
/// <param name="Price">What it adds to one item; zero when it is a free choice.</param>
/// <param name="IsSoldOut">Whether it is sold out, which stops the line.</param>
public sealed record QuoteOptionResponse(Guid Id, string Name, Money Price, bool IsSoldOut)
{
    internal static IReadOnlyList<QuoteOptionResponse> From(IReadOnlyList<PricedOption> options) =>
        [.. options.Select(option => new QuoteOptionResponse(option.ModifierOptionId, option.Name, option.Price, option.IsSoldOut))];
}

/// <summary>One tax on the order.</summary>
/// <param name="Name">What receipts call it.</param>
/// <param name="Rate">The rate as a fraction.</param>
/// <param name="Amount">The tax.</param>
public sealed record QuoteTaxResponse(string Name, decimal Rate, Money Amount);
