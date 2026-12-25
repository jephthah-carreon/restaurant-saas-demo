using Demo.Api.Access;
using Demo.Api.Errors;
using Demo.Data;
using Demo.Features.Ordering;
using Demo.Platform.Errors;
using Demo.Platform.Monetary;
using Demo.Platform.Ordering;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Storefront;

/// <summary>Following an order by its private link (D10.3 (5)).</summary>
internal static class TrackingEndpoints
{
    public static void Map(RouteGroupBuilder restaurant) =>
        restaurant.MapGroup("/orders").WithTags("Orders").MapPost("/tracking", FindAsync)
            .AllowAnonymousAccess()
            .WithSummary("Where an order is")
            .WithDescription("Send the token from the order's private link. It goes in the body, so it never stands in a log of addresses. "
                + "The answer has no personal details: people pass links on.")
            .ProducesProblem(StatusCodes.Status404NotFound);

    private static async Task<Results<Ok<TrackedOrderResponse>, ProblemHttpResult>> FindAsync(
        TrackOrderRequest request, DemoDbContext db, HttpContext context, CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        if (string.IsNullOrEmpty(request.Token)
            || await db.Orders.WithToken(request.Token)
                .Include(row => row.Lines).ThenInclude(line => line.Options).Include(row => row.Taxes).Include(row => row.Discounts).Include(row => row.History)
                .AsSplitQuery().SingleOrDefaultAsync(cancellationToken) is not { } order)
        {
            return ApiProblems.For(ErrorCatalogue.NotFound, "There's no order for this link.");
        }

        var restaurant = await db.Tenants.Where(row => row.Id == order.TenantId).Select(row => row.Name).SingleAsync(cancellationToken);
        var store = await db.Stores.IncludeArchived().SingleAsync(row => row.Id == order.StoreId, cancellationToken);
        var sells = await db.SellingStores().AnyAsync(row => row.Id == store.Id, cancellationToken);
        return TypedResults.Ok(TrackedOrderResponse.From(order, restaurant, new(sells ? store.Slug : null, store.Name, store.TimeZone)));
    }
}

/// <summary>Asks where an order is.</summary>
public sealed record TrackOrderRequest
{
    /// <summary>The token from the order's link. A wrong or missing one is answered with 404.</summary>
    public string? Token { get; init; }
}

/// <summary>An order as anyone with its link sees it.</summary>
/// <param name="RestaurantName">The restaurant.</param>
/// <param name="Store">The store that makes it.</param>
/// <param name="Number">What people call it by.</param>
/// <param name="Type">How the customer gets it.</param>
/// <param name="Status">Where it is.</param>
/// <param name="PickupAt">When the customer wants to pick it up; null for as soon as possible.</param>
/// <param name="TableNumber">The table it comes to; null for other types of order.</param>
/// <param name="Steps">Every status it had, in order.</param>
/// <param name="Lines">What was sold, charges such as the delivery fee included.</param>
/// <param name="Subtotal">The items, before charges, discounts, tax and tip.</param>
/// <param name="Discount">All discounts together.</param>
/// <param name="StaffDiscount">The part of it that the store's staff gave after the order was placed.</param>
/// <param name="Taxes">Each tax on the whole order that isn't zero.</param>
/// <param name="PricesIncludeTax">Whether the taxes are inside the amounts, not on top.</param>
/// <param name="Tip">The tip.</param>
/// <param name="Total">What the customer pays.</param>
/// <param name="Refunded">What the store gave back, or is giving back.</param>
/// <param name="Receipt">What makes it a receipt; null while nothing is paid.</param>
public sealed record TrackedOrderResponse(
    string RestaurantName,
    TrackedStoreResponse Store,
    int Number,
    OrderType Type,
    OrderStatus Status,
    DateTimeOffset? PickupAt,
    string? TableNumber,
    IReadOnlyList<TrackedStepResponse> Steps,
    IReadOnlyList<TrackedLineResponse> Lines,
    Money Subtotal,
    Money Discount,
    Money StaffDiscount,
    IReadOnlyList<TrackedTaxResponse> Taxes,
    bool PricesIncludeTax,
    Money Tip,
    Money Total,
    Money Refunded,
    TrackedReceiptResponse? Receipt)
{
    internal static TrackedOrderResponse From(Order order, string restaurantName, TrackedStoreResponse store)
    {
        return new(
            restaurantName,
            store,
            order.Number,
            order.Type,
            order.Status,
            order.PickupAtUtc is { } pickup ? new(pickup, TimeSpan.Zero) : null,
            order.TableNumber,
            [.. order.History.OrderBy(step => step.AtUtc).ThenBy(step => step.From is null ? 0 : 1)
                .Select(step => new TrackedStepResponse(step.To, new(step.AtUtc, TimeSpan.Zero)))],
            [.. order.Lines.OrderBy(line => line.SortOrder).Select(line => new TrackedLineResponse(
                line.Id,
                line.Kind,
                line.ParentLineId,
                line.Name,
                line.Quantity,
                [.. line.Options.OrderBy(option => option.SortOrder).Select(option => option.Name)],
                Of(order.WholeOf(line, row => row.TotalMinor))))],
            Of(order.SubtotalMinor),
            Of(order.DiscountMinor),
            Of(order.Discounts.Where(discount => discount.Kind == OrderDiscountKind.Comp).Sum(discount => discount.AmountMinor)),
            [.. order.Taxes.Where(tax => tax.TaxMinor > 0).OrderBy(tax => tax.SortOrder).Select(tax => new TrackedTaxResponse(tax.Name, Of(tax.TaxMinor)))],
            order.PricesIncludeTax,
            Of(order.TipMinor),
            Of(order.TotalMinor),
            Of(order.RefundedMinor),
            order.PaymentStatus == PaymentStatus.Unpaid
                ? null
                : new(order.ReceiptTitle ?? "Receipt", order.TaxId is null ? null : order.TaxIdLabel, order.TaxId));

        Money Of(long minor) => Money.FromMinor(minor, order.Currency);
    }
}

/// <summary>What the store's receipts said when the order was placed.</summary>
/// <param name="Title">Its title, such as Tax invoice.</param>
/// <param name="TaxIdLabel">What the tax number is called; null when there is none.</param>
/// <param name="TaxId">The store's tax number.</param>
public sealed record TrackedReceiptResponse(string Title, string? TaxIdLabel, string? TaxId);

/// <summary>The store that makes an order.</summary>
/// <param name="Slug">Its address on the storefront; null when it no longer sells there.</param>
/// <param name="Name">Its name now.</param>
/// <param name="TimeZone">The IANA time zone of its clock.</param>
public sealed record TrackedStoreResponse(string? Slug, string Name, string TimeZone);

/// <summary>A step in an order's life.</summary>
/// <param name="Status">The status it got.</param>
/// <param name="At">When.</param>
public sealed record TrackedStepResponse(OrderStatus Status, DateTimeOffset At);

/// <summary>A line of an order, as it was sold.</summary>
/// <param name="Id">The line.</param>
/// <param name="Kind">What it is for.</param>
/// <param name="ParentLineId">The combo a part belongs to.</param>
/// <param name="Name">Its name when it was sold.</param>
/// <param name="Quantity">How many.</param>
/// <param name="Options">The choices made for it.</param>
/// <param name="Total">The price of all of them. A combo's includes its parts, whose own totals are their shares of it.</param>
public sealed record TrackedLineResponse(
    Guid Id, OrderLineKind Kind, Guid? ParentLineId, string Name, int Quantity, IReadOnlyList<string> Options, Money Total);

/// <summary>A tax on the whole order.</summary>
/// <param name="Name">Its name on the receipt.</param>
/// <param name="Amount">The tax.</param>
public sealed record TrackedTaxResponse(string Name, Money Amount);
