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
        string storeSlug, CartRequest request, DemoDbContext db, StoreTermsReader reader, OrderPricer pricer, TimeProvider time, CancellationToken cancellationToken)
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

        var terms = await reader.ReadAsync(store, MenuChannel.Web, time.GetUtcNow().UtcDateTime, cancellationToken);
        return cart.Tip?.Amount is { } tip && tip.Currency != terms.Currency
            ? ApiProblems.Validation(CartRequest.WrongTip(terms.Currency))
            : TypedResults.Ok(QuoteResponse.From(await pricer.PriceAsync(terms, cart, cancellationToken), terms));
    }
}

/// <summary>What a customer wants to order. Prices aren't part of it.</summary>
public sealed record CartRequest
{
    /// <summary>How the customer gets the food. Required.</summary>
    public OrderType? OrderType { get; init; }

    /// <summary>1 to 20 lines. Required.</summary>
    public IReadOnlyList<CartLineRequest?>? Lines { get; init; }

    /// <summary>A tip; null for none.</summary>
    public CartTipRequest? Tip { get; init; }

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
        }

        if (Tip is { Percent: not null, Amount: not null })
        {
            errors[nameof(Tip)] = ["Send a percentage or an amount, not both."];
        }
        else if (Tip?.Amount is { Amount: < 0 or > CartTip.MaxAmount } amount)
        {
            errors = errors.Concat(WrongTip(amount.Currency)).ToDictionary();
        }

        return errors.Count > 0
            ? (null, errors)
            : (new Cart(
                OrderSource.Web,
                OrderType!.Value,
                [.. Lines.Select(line => new CartLine(line!.MenuItemId!.Value, line.Quantity!.Value, line.OptionIds ?? []))],
                Tip is null ? null : new CartTip(Tip.Percent, Tip.Amount)), errors);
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
/// <param name="DeliveryFee">The delivery fee; null for other types of order.</param>
/// <param name="Surcharge">The store's surcharge today; null when none applies.</param>
/// <param name="Tip">The tip.</param>
/// <param name="Taxes">Each tax that applies.</param>
/// <param name="Tax">Every tax added up.</param>
/// <param name="Total">What the customer pays.</param>
/// <param name="Problems">What stops the order as a whole; a line's own problem is on the line.</param>
/// <param name="CanBePlaced">Whether nothing stops the order.</param>
/// <param name="TipPercentages">The tips the store offers; empty when it takes none.</param>
public sealed record QuoteResponse(
    bool PricesIncludeTax,
    IReadOnlyList<QuoteLineResponse> Lines,
    Money Subtotal,
    Money? DeliveryFee,
    QuoteSurchargeResponse? Surcharge,
    Money Tip,
    IReadOnlyList<QuoteTaxResponse> Taxes,
    Money Tax,
    Money Total,
    IReadOnlyList<OrderProblem> Problems,
    bool CanBePlaced,
    IReadOnlyList<int> TipPercentages)
{
    internal static QuoteResponse From(PricedOrder order, StoreTerms terms) => new(
        order.PricesIncludeTax,
        [
            .. order.Lines.Select(line => new QuoteLineResponse(
                line.MenuItemId,
                line.Name,
                line.Quantity,
                [.. line.Options.Select(option => new QuoteOptionResponse(option.ModifierOptionId, option.Name, option.Price, option.IsSoldOut))],
                line.UnitPrice,
                line.Total,
                line.Problem)),
        ],
        order.Subtotal,
        order.DeliveryFee,
        order.Surcharge is { } surcharge ? new(surcharge.Name, surcharge.Amount) : null,
        order.Tip,
        [.. order.Taxes.Where(tax => tax.Tax.Minor != 0).Select(tax => new QuoteTaxResponse(tax.Name, tax.Rate, tax.Tax))],
        order.Tax,
        order.Total,
        order.Problems,
        order.CanBePlaced,
        terms.Payments.TipsEnabled ? terms.Payments.TipPercentages : []);
}

/// <summary>A day or holiday surcharge on the order.</summary>
/// <param name="Name">What receipts call it, with its percent.</param>
/// <param name="Amount">What it adds, before any tax on top.</param>
public sealed record QuoteSurchargeResponse(string Name, Money Amount);

/// <summary>A line of the cart at the store's prices.</summary>
/// <param name="MenuItemId">The item.</param>
/// <param name="Name">Its name; null when it isn't on the menu.</param>
/// <param name="Quantity">How many.</param>
/// <param name="Options">Its choices, in menu order.</param>
/// <param name="UnitPrice">One with its choices; zero when the line has a problem.</param>
/// <param name="Total">All of them; zero when the line has a problem.</param>
/// <param name="Problem">Why it can't be ordered; null when it can.</param>
public sealed record QuoteLineResponse(
    Guid MenuItemId, string? Name, int Quantity, IReadOnlyList<QuoteOptionResponse> Options, Money UnitPrice, Money Total, LineProblem? Problem);

/// <summary>A choice on a line.</summary>
/// <param name="Id">The option.</param>
/// <param name="Name">Its name.</param>
/// <param name="Price">What it adds to one item; zero when it is a free choice.</param>
/// <param name="IsSoldOut">Whether it is sold out, which stops the line.</param>
public sealed record QuoteOptionResponse(Guid Id, string Name, Money Price, bool IsSoldOut);

/// <summary>One tax on the order.</summary>
/// <param name="Name">What receipts call it.</param>
/// <param name="Rate">The rate as a fraction.</param>
/// <param name="Amount">The tax.</param>
public sealed record QuoteTaxResponse(string Name, decimal Rate, Money Amount);
