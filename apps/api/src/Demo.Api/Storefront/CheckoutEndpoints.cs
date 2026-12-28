using System.ComponentModel.DataAnnotations;
using Demo.Api.Access;
using Demo.Api.DemoSignIn;
using Demo.Api.Errors;
using Demo.Api.Idempotency;
using Demo.Api.RateLimiting;
using Demo.Api.Text;
using Demo.Data;
using Demo.Data.Payments;
using Demo.Features.Menus;
using Demo.Features.Ordering;
using Demo.Features.Storefront;
using Demo.Platform.Email;
using Demo.Platform.Errors;
using Demo.Platform.Identity;
using Demo.Platform.Monetary;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Demo.Api.Storefront;

/// <summary>Placing an order and starting its payment (D10.3).</summary>
internal static partial class CheckoutEndpoints
{
    public static void Map(RouteGroupBuilder storefront)
    {
        storefront.MapGroup("/checkout").WithTags("Checkout").MapGet("/", OptionsAsync)
            .AllowAnonymousAccess()
            .WithSummary("What a customer can choose at checkout")
            .WithDescription("The pickup times left today and who takes the payment. A demo also gives made-up details to start with, and a shared demo restaurant takes no others.")
            .ProducesProblem(StatusCodes.Status404NotFound);
        storefront.MapGroup("/orders").WithTags("Checkout").MapPost("/payment", FindPaymentAsync)
            .AllowAnonymousAccess()
            .WithSummary("How to pay an order placed earlier")
            .WithDescription("Send the order's token. A browser keeps only that one, and asks here again for what the payment form needs.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        storefront.MapGroup("/orders").WithTags("Checkout").MapPost("/", PlaceAsync)
            .AllowAnonymousAccess()
            .RequiresIdempotencyKey()
            .WithRateLimit(RateLimits.Checkout)
            .WithSummary("Place an order")
            .WithDescription(
                "Prices the cart again, holds the pickup time and starts the payment. The order waits for that payment. " +
                "A 409 checkout.total_changed or checkout.not_orderable has the new price in quote, and nothing was charged. " +
                "Dine-in needs the token from the table's QR code; a changed or replaced one is a 409 checkout.table_code_invalid.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
    }

    private static async Task<Results<Ok<CheckoutOptionsResponse>, ProblemHttpResult>> OptionsAsync(
        string storeSlug,
        DemoDbContext db,
        IPaymentGateway gateway,
        IOptionsSnapshot<DemoOptions> demo,
        TimeProvider time,
        ILogger<PlaceOrderRequest> logger,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (await db.SellingStores().SingleOrDefaultAsync(store => store.Slug == storeSlug, cancellationToken) is not { } store)
        {
            return StorefrontStores.NotFound();
        }

        var settings = await db.OrderingOfAsync(store, cancellationToken);
        var takesWallets = !await db.StorePaymentSettings.AnyAsync(row => row.StoreId == store.Id && !row.WebWallets, cancellationToken);
        var times = await db.PickupTimesWithRoomAsync(store, settings, time.GetUtcNow().UtcDateTime, [], cancellationToken);
        var shared = await TakesSamplesOnlyAsync(db, store, cancellationToken);
        context.Response.Headers.CacheControl = "no-store";
        return TypedResults.Ok(new CheckoutOptionsResponse(
            [.. times.Select(at => new DateTimeOffset(at))],
            shared || demo.Value.Enabled ? CheckoutSampleResponse.From(CheckoutSamples.Any(store.TaxMarket)) : null,
            shared ? CheckoutSamples.Instructions : null,
            !shared,
            PaymentOf(gateway, await db.PaymentAccountOfAsync(store.TenantId, cancellationToken), takesWallets, logger)));
    }

    private static CheckoutPaymentResponse? PaymentOf(IPaymentGateway gateway, PaymentAccount account, bool takesWallets, ILogger logger)
    {
        try
        {
            return new(gateway.Provider, gateway.PublicKeyOf(account), takesWallets);
        }
        catch (PaymentProviderException exception)
        {
            LogNoPayments(logger, account.Market, exception.Message);
            return null;
        }
    }

    [LoggerMessage(LogLevel.Error, "Checkout can't take payments in {Market}: {Reason}")]
    private static partial void LogNoPayments(ILogger logger, Market market, string reason);

    private static async Task<Results<Created<OrderPlacedResponse>, ValidationProblem, ProblemHttpResult>> PlaceAsync(
        string storeSlug,
        PlaceOrderRequest request,
        DemoDbContext db,
        StoreTermsReader reader,
        Checkout checkout,
        TableTokens tables,
        TimeProvider time,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (await db.SellingStores().SingleOrDefaultAsync(store => store.Slug == storeSlug, cancellationToken) is not { } store)
        {
            return StorefrontStores.NotFound();
        }

        var terms = await reader.ReadAsync(store, MenuChannel.Web, time.GetUtcNow().UtcDateTime, cancellationToken);
        var (order, errors) = request.Read(IdempotencyMiddleware.KeyOf(context), terms.Currency);
        if (order is null)
        {
            return ApiProblems.Validation(errors);
        }

        if (await TakesSamplesOnlyAsync(db, store, cancellationToken)
            && !CheckoutSamples.Holds(store.TaxMarket, order.Contact, order.Address, order.Instructions))
        {
            return ApiProblems.For(
                ErrorCatalogue.DemoActionBlocked, "This is a public demo, so this restaurant takes only the made-up details it offers.");
        }

        if (order.Cart.Type == OrderType.DineIn)
        {
            if (await db.TableOfAsync(tables, request.Table!, cancellationToken) is not { } table || table.StoreId != store.Id)
            {
                return ApiProblems.For(ErrorCatalogue.CheckoutTableCodeInvalid, "Nothing was charged. Scan the code on your table again.");
            }

            order = order with { TableNumber = table.Name };
        }

        var result = await checkout.PlaceAsync(store, terms, order, cancellationToken);
        if (result.Placed is not { } placed)
        {
            return Refusal(result, terms);
        }

        context.Response.Headers.CacheControl = "no-store";
        return TypedResults.Created((string?)null, new OrderPlacedResponse(
            placed.Number,
            placed.Token,
            result.Quote.Total,
            new(checkout.Provider, placed.Payment.ClientSecret, placed.Payment.PublicKey)));
    }

    private static async Task<Results<Ok<OrderPaymentResponse>, ValidationProblem, ProblemHttpResult>> FindPaymentAsync(
        string storeSlug,
        FindOrderPaymentRequest request,
        DemoDbContext db,
        IPaymentGateway gateway,
        ILogger<PlaceOrderRequest> logger,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (await db.SellingStores().SingleOrDefaultAsync(store => store.Slug == storeSlug, cancellationToken) is not { } store)
        {
            return StorefrontStores.NotFound();
        }

        var hash = AccountTokens.Hash(request.Token!);
        var id = await db.Orders
            .Where(order => order.StoreId == store.Id && order.TrackingTokenHash == hash)
            .SelectMany(order => order.Payments.Where(payment => payment.Provider == gateway.Provider && payment.ProviderPaymentId != null))
            .OrderByDescending(payment => payment.CreatedAtUtc)
            .Select(payment => payment.ProviderPaymentId)
            .FirstOrDefaultAsync(cancellationToken);
        if (id is null)
        {
            return ApiProblems.Validation(nameof(request.Token), ["There's no order to pay with this token."]);
        }

        var account = await db.PaymentAccountOfAsync(store.TenantId, cancellationToken);
        try
        {
            var payment = await gateway.FindAsync(account, id, cancellationToken);
            context.Response.Headers.CacheControl = "no-store";
            return TypedResults.Ok(new OrderPaymentResponse(gateway.Provider, payment.ClientSecret, payment.PublicKey));
        }
        catch (PaymentProviderException exception)
        {
            LogNotFound(logger, account.Market, exception.Message);
            return ApiProblems.For(ErrorCatalogue.CheckoutPaymentUnavailable, "The payment couldn't be looked up. Try again in a moment.");
        }
    }

    [LoggerMessage(LogLevel.Error, "A payment in {Market} couldn't be looked up: {Reason}")]
    private static partial void LogNotFound(ILogger logger, Market market, string reason);

    private static ProblemHttpResult Refusal(CheckoutResult result, StoreTerms terms) => result.Outcome switch
    {
        CheckoutOutcome.NotOrderable => ApiProblems.For(ErrorCatalogue.CheckoutNotOrderable, extensions: Quote(result, terms)),
        CheckoutOutcome.TotalChanged => ApiProblems.For(ErrorCatalogue.CheckoutTotalChanged, "Nothing was charged.", Quote(result, terms)),
        CheckoutOutcome.PickupTimeGone => ApiProblems.For(ErrorCatalogue.CheckoutPickupTimeGone, "Choose another pickup time."),
        CheckoutOutcome.AlreadyPaid => ApiProblems.For(ErrorCatalogue.CheckoutAlreadyPaid, "The earlier order is paid or being paid."),
        CheckoutOutcome.TotalTooSmall => ApiProblems.For(ErrorCatalogue.CheckoutTotalTooSmall, "The total is too small to pay by card. Add something, or order without the promo code if you used one."),
        CheckoutOutcome.PaymentUnavailable => ApiProblems.For(ErrorCatalogue.CheckoutPaymentUnavailable, "Nothing was charged. Try again in a moment."),
        CheckoutOutcome.LimitReached => ApiProblems.For(
            ErrorCatalogue.CheckoutOrderLimitReached, $"This demo restaurant takes {Checkout.VisitorOrdersPerDay} orders a day, and it has had them. Nothing was charged."),
        _ => ApiProblems.For(ErrorCatalogue.Conflict, "The order was changed by another request."),
    };

    private static IEnumerable<KeyValuePair<string, object?>> Quote(CheckoutResult result, StoreTerms terms) =>
        [new("quote", QuoteResponse.From(result.Quote, terms))];

    private static Task<bool> TakesSamplesOnlyAsync(DemoDbContext db, Store store, CancellationToken cancellationToken) =>
        db.Tenants.Where(tenant => tenant.Id == store.TenantId).Select(tenant => tenant.IsSeeded || tenant.VisitorId != null).SingleAsync(cancellationToken);
}

/// <summary>An order to place. The server works out what it costs.</summary>
public sealed record PlaceOrderRequest
{
    /// <summary>What to order. Required.</summary>
    [Required]
    public CartRequest? Cart { get; init; }

    /// <summary>The total the customer saw. Another one now is refused. Required.</summary>
    [Required]
    public Money? Total { get; init; }

    /// <summary>Who orders. Required.</summary>
    [Required]
    public ContactRequest? Contact { get; init; }

    /// <summary>Where it goes. Required for a delivery, and ignored otherwise.</summary>
    public AddressRequest? Address { get; init; }

    /// <summary>One of the store's pickup times; null for as soon as possible.</summary>
    public DateTimeOffset? PickupAt { get; init; }

    /// <summary>The token from the QR code on the table. Required for dine-in, and refused otherwise.</summary>
    [MaxLength(100)]
    public string? Table { get; init; }

    /// <summary>A note for the kitchen or the courier.</summary>
    [MaxLength(Order.MaxInstructionsLength), RegularExpression(TextRules.Lines, ErrorMessage = TextRules.LinesError)]
    public string? Instructions { get; init; }

    /// <summary>The token of an unpaid order that this one takes the place of.</summary>
    [MaxLength(100)]
    public string? Replaces { get; init; }

    /// <summary>The Idempotency-Key of an order that was sent before and never answered: this one takes its place if it was placed.</summary>
    public Guid? ReplacesAttempt { get; init; }

    /// <summary>The order, or what is wrong with it by field.</summary>
    internal (CheckoutRequest? Order, Dictionary<string, string[]> Errors) Read(Guid key, string currency)
    {
        var (cart, cartErrors) = Cart!.Read();
        if (cart?.Tip?.Amount is { } tip && tip.Currency != currency)
        {
            cartErrors = CartRequest.WrongTip(currency);
        }

        var errors = cartErrors.ToDictionary(error => $"{nameof(Cart)}.{error.Key}", error => error.Value);
        if (Total!.Currency != currency)
        {
            errors[nameof(Total)] = [$"Send the total in {currency}."];
        }

        if (EmailSenders.PlainAddress(Contact!.Email!.Trim()) is null)
        {
            errors[$"{nameof(Contact)}.{nameof(ContactRequest.Email)}"] = ["Enter one email address, such as name@example.com."];
        }

        if (cart is { Type: OrderType.Delivery } && Address is null)
        {
            errors[nameof(Address)] = ["Enter the delivery address."];
        }

        if (cart is { Type: OrderType.DineIn } && string.IsNullOrWhiteSpace(Table))
        {
            errors[$"{nameof(Cart)}.{nameof(CartRequest.OrderType)}"] = ["Scan the code on your table to order there."];
        }

        if (cart is { Type: not OrderType.DineIn } && !string.IsNullOrWhiteSpace(Table))
        {
            errors[nameof(Table)] = ["Only a dine-in order can have a table."];
        }

        if (cart is { Type: not OrderType.Pickup } && PickupAt is not null)
        {
            errors[nameof(PickupAt)] = ["Only a pickup order can have a pickup time."];
        }

        return cart is null || errors.Count > 0
            ? (null, errors)
            : (new(
                key,
                cart with { PickupAtUtc = PickupAt?.UtcDateTime },
                Total,
                new(Contact!.Name!.Trim(), Contact.Email!.Trim(), Contact.Phone!.Trim()),
                cart.Type == OrderType.Delivery ? Address!.Read() : null,
                string.IsNullOrWhiteSpace(Instructions) ? null : Instructions.Trim(),
                string.IsNullOrWhiteSpace(Replaces) ? null : Replaces,
                ReplacesAttempt), errors);
    }
}

/// <summary>Who orders.</summary>
public sealed record ContactRequest
{
    /// <summary>The name to call out. Required.</summary>
    [Required, MaxLength(Customer.MaxNameLength), RegularExpression(TextRules.OneLine, ErrorMessage = TextRules.OneLineError)]
    public string? Name { get; init; }

    /// <summary>Where the confirmation goes. Required.</summary>
    [Required, EmailAddress, MaxLength(Customer.MaxEmailLength)]
    public string? Email { get; init; }

    /// <summary>Required.</summary>
    [Required, MaxLength(Customer.MaxPhoneLength), RegularExpression(TextRules.OneLine, ErrorMessage = TextRules.OneLineError)]
    public string? Phone { get; init; }
}

/// <summary>A delivery address.</summary>
public sealed record AddressRequest
{
    /// <summary>Street and number. Required.</summary>
    [Required, MaxLength(Order.MaxAddressLineLength), RegularExpression(TextRules.OneLine, ErrorMessage = TextRules.OneLineError)]
    public string? Line1 { get; init; }

    /// <summary>Flat, floor or building.</summary>
    [MaxLength(Order.MaxAddressLineLength), RegularExpression(TextRules.OneLine, ErrorMessage = TextRules.OneLineError)]
    public string? Line2 { get; init; }

    /// <summary>City or suburb. Required.</summary>
    [Required, MaxLength(Order.MaxCityLength), RegularExpression(TextRules.OneLine, ErrorMessage = TextRules.OneLineError)]
    public string? City { get; init; }

    /// <summary>State or region. Required.</summary>
    [Required, MaxLength(Order.MaxRegionLength), RegularExpression(TextRules.OneLine, ErrorMessage = TextRules.OneLineError)]
    public string? Region { get; init; }

    /// <summary>Required.</summary>
    [Required, MaxLength(Order.MaxPostalCodeLength), RegularExpression(TextRules.OneLine, ErrorMessage = TextRules.OneLineError)]
    public string? PostalCode { get; init; }

    internal DeliveryAddress Read() =>
        new(Line1!.Trim(), string.IsNullOrWhiteSpace(Line2) ? null : Line2.Trim(), City!.Trim(), Region!.Trim(), PostalCode!.Trim());
}

/// <summary>An order that waits for its payment.</summary>
/// <param name="Number">The number to call it by today.</param>
/// <param name="Token">Opens the order later, so only the customer should have it.</param>
/// <param name="Total">What to pay.</param>
/// <param name="Payment">How to pay it.</param>
public sealed record OrderPlacedResponse(int Number, string Token, Money Total, OrderPaymentResponse Payment);

/// <summary>Asks how to pay an order placed earlier.</summary>
public sealed record FindOrderPaymentRequest
{
    /// <summary>The order's token, as placing it was answered with. Required.</summary>
    [Required, MaxLength(200)]
    public string? Token { get; init; }
}

/// <summary>What the payment form needs.</summary>
/// <param name="Provider">Who takes the payment: <c>stripe</c>, or <c>test</c>, which takes no money.</param>
/// <param name="ClientSecret">Lets this browser pay this order.</param>
/// <param name="PublicKey">The provider's key for browsers; null when it needs none.</param>
public sealed record OrderPaymentResponse(string Provider, string? ClientSecret, string? PublicKey);

/// <summary>What a customer can choose at checkout.</summary>
/// <param name="PickupTimes">The pickup times left today, in order.</param>
/// <param name="Sample">Made-up details to start with; null outside a demo.</param>
/// <param name="Instructions">The notes to choose from; null when customers write their own.</param>
/// <param name="TakesOwnDetails">Whether customers may enter their own details. If not, only the sample's are taken.</param>
/// <param name="Payment">Who takes the payment; null when none can be taken now.</param>
public sealed record CheckoutOptionsResponse(
    IReadOnlyList<DateTimeOffset> PickupTimes,
    CheckoutSampleResponse? Sample,
    IReadOnlyList<string>? Instructions,
    bool TakesOwnDetails,
    CheckoutPaymentResponse? Payment);

/// <summary>What the payment form needs before there is an order.</summary>
/// <param name="Provider">Who takes the payment: <c>stripe</c>, or <c>test</c>, which takes no money.</param>
/// <param name="PublicKey">The provider's key for browsers; null when it needs none.</param>
/// <param name="Wallets">Whether to offer wallets such as Apple Pay and Google Pay beside cards.</param>
public sealed record CheckoutPaymentResponse(string Provider, string? PublicKey, bool Wallets);

/// <summary>A made-up customer.</summary>
public sealed record CheckoutSampleResponse(CheckoutContactResponse Contact, CheckoutAddressResponse Address)
{
    internal static CheckoutSampleResponse From(CheckoutSample sample) => new(
        new(sample.Contact.Name, sample.Contact.Email, sample.Contact.Phone),
        new(sample.Address.Line1, sample.Address.Line2, sample.Address.City, sample.Address.Region, sample.Address.PostalCode));
}

/// <summary>Who orders.</summary>
public sealed record CheckoutContactResponse(string Name, string Email, string Phone);

/// <summary>A delivery address.</summary>
public sealed record CheckoutAddressResponse(string Line1, string? Line2, string City, string Region, string PostalCode);
