using System.ComponentModel;
using Demo.Api.Access;
using Demo.Api.Auth;
using Demo.Api.Errors;
using Demo.Api.Support;
using Demo.Api.Tenancy;
using Demo.Api.Text;
using Demo.Data;
using Demo.Data.Customers;
using Demo.Platform.Access;
using Demo.Platform.Errors;
using Demo.Platform.Monetary;
using Demo.Platform.Ordering;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Customers;

/// <summary>The restaurant's customers, for its staff (D9.5 (1), (2)).</summary>
internal static class CustomerEndpoints
{
    private const int DefaultLimit = 50;
    private const int MaxLimit = 200;
    private const string SharedTenantReason = "This is a demo restaurant that visitors share, so its customers can't be erased.";
    private const string SupportReason = "This support session can only look, so it can't erase the customer's details.";

    public static void Map(RouteGroupBuilder backoffice)
    {
        var customers = backoffice.MapGroup("/customers")
            .WithTags("Customers")
            .RequirePermission(Permissions.Customers.Read)
            .NeverCached();
        // A search has names and email addresses in it, and an address ends up in logs and histories. So it is sent as a body,
        // though it changes nothing, and a support visit that only reads may use it.
        customers.MapPost("/search", SearchAsync)
            .WithMetadata(new ChangesNothing())
            .AllowSupportSession()
            .WithSummary("Find customers")
            .WithDescription("Everyone who ordered from the restaurant, in any store, those who ordered last first. "
                + "Changes nothing; it is a POST so that what is searched for is in no address.")
            .ProducesValidationProblem();
        customers.MapGet("/{customerId:guid}", GetAsync)
            .WithSummary("One customer")
            .ProducesProblem(StatusCodes.Status404NotFound);
        customers.MapGet("/{customerId:guid}/orders", OrdersAsync)
            .WithSummary("A customer's orders")
            .WithDescription("Those in the stores you work in, the latest first, also the ones that weren't paid. So there can be fewer or more than orderCount says.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);
        customers.MapPost("/{customerId:guid}/erase", EraseAsync)
            .RequirePermission(Permissions.Customers.Erase)
            .RequireAllStores()
            .RequireRecentSignIn()
            .WithSummary("Erase a customer's details")
            .WithDescription("Empties the name, email address, phone number, addresses, instructions, tracking links, refund notes, the reasons for discounts and kept order emails "
                + "of the customer and of all their orders, in every store. It can't be undone. Amounts, items, taxes and payments stay. "
                + "A 409 customer.order_under_way means one of their orders isn't finished. A 403 auth.step_up_required means the last sign-in "
                + "is over 5 minutes ago: sign in again. Erasing them again changes nothing. Refused in a shared demo restaurant.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> EraseAsync(
        Guid customerId, CustomerErasing erasing, DemoDbContext db, ITenantContext tenant, CancellationToken cancellationToken)
    {
        if (await IsSharedAsync(db, tenant, cancellationToken))
        {
            return ApiProblems.For(ErrorCatalogue.DemoActionBlocked, SharedTenantReason);
        }

        return await erasing.EraseAsync(customerId, cancellationToken) switch
        {
            CustomerErasure.Erased => TypedResults.NoContent(),
            CustomerErasure.OrderUnderWay => ApiProblems.For(
                ErrorCatalogue.CustomerOrderUnderWay,
                "One of this customer's orders isn't finished, so their details are still needed. Erase them once it is."),
            _ => NotFound(),
        };
    }

    private static async Task<Results<Ok<CustomerPageResponse>, ValidationProblem>> SearchAsync(
        CustomerSearchRequest request, DemoDbContext db, CancellationToken cancellationToken)
    {
        var search = request.Search?.Trim() ?? "";
        var (limit, after, errors) = Page(request.Limit, request.Cursor, "customers");
        if (search.Length > Customer.MaxEmailLength)
        {
            errors["search"] = [$"Search for up to {Customer.MaxEmailLength} characters."];
        }

        if (errors.Count > 0)
        {
            return ApiProblems.Validation(errors);
        }

        var customers = search.Length == 0 ? db.Customers : Matching(db.Customers, search);
        if (after is var (at, id))
        {
            customers = customers.Where(customer => customer.LastOrderAtUtc < at || (customer.LastOrderAtUtc == at && customer.Id.CompareTo(id) < 0));
        }

        var rows = await customers
            .OrderByDescending(customer => customer.LastOrderAtUtc).ThenByDescending(customer => customer.Id)
            .Take(limit + 1)
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        return TypedResults.Ok(new CustomerPageResponse(
            [.. rows.Take(limit).Select(ResponseFor)],
            rows.Count > limit ? TimeCursor.Encode(rows[limit - 1].LastOrderAtUtc, rows[limit - 1].Id) : null));
    }

    private static async Task<Results<Ok<CustomerResponse>, ProblemHttpResult>> GetAsync(
        Guid customerId, DemoDbContext db, ITenantContext tenant, HttpContext context, CancellationToken cancellationToken) =>
        await db.Customers.AsNoTracking().SingleOrDefaultAsync(row => row.Id == customerId, cancellationToken) is { } customer
            ? TypedResults.Ok(ResponseFor(customer) with
            {
                EraseRefusal = SupportAuthentication.Visit(context) is { ChangesAllowed: false } ? SupportReason
                    : await IsSharedAsync(db, tenant, cancellationToken) ? SharedTenantReason
                    : null,
            })
            : NotFound();

    private static Task<bool> IsSharedAsync(DemoDbContext db, ITenantContext tenant, CancellationToken cancellationToken) =>
        db.Tenants.Where(row => row.Id == tenant.TenantId).Select(row => row.IsSeeded).SingleAsync(cancellationToken);

    private static async Task<Results<Ok<CustomerOrderPageResponse>, ValidationProblem, ProblemHttpResult>> OrdersAsync(
        Guid customerId, [AsParameters] CustomerOrderQuery query, DemoDbContext db, IMemberAccessProvider members, CancellationToken cancellationToken)
    {
        if (!await db.Customers.AnyAsync(customer => customer.Id == customerId, cancellationToken))
        {
            return NotFound();
        }

        var (limit, after, errors) = Page(query.Limit, query.Cursor, "orders");
        if (errors.Count > 0)
        {
            return ApiProblems.Validation(errors);
        }

        // The archived stores too: their orders are still the customer's.
        var stores = await db.StoresOf(await members.GetAsync(cancellationToken)).IncludeArchived()
            .ToDictionaryAsync(store => store.Id, store => store.Name, cancellationToken);
        var orders = db.Orders.Where(order => order.CustomerId == customerId && stores.Keys.Contains(order.StoreId));
        if (after is var (at, id))
        {
            orders = orders.Where(order => order.PlacedAtUtc < at || (order.PlacedAtUtc == at && order.Id.CompareTo(id) < 0));
        }

        var rows = await orders
            .OrderByDescending(order => order.PlacedAtUtc).ThenByDescending(order => order.Id)
            .Take(limit + 1)
            .Select(order => new
            {
                order.Id,
                order.StoreId,
                order.Number,
                order.BusinessDate,
                order.PlacedAtUtc,
                order.Type,
                order.Status,
                order.PaymentStatus,
                order.TotalMinor,
                order.Currency,
            })
            .ToListAsync(cancellationToken);
        var page = rows.Take(limit).Select(row => new CustomerOrderResponse(
            row.Id,
            row.StoreId,
            stores[row.StoreId],
            row.Number,
            row.BusinessDate,
            Utc(row.PlacedAtUtc),
            row.Type,
            row.Status,
            row.PaymentStatus,
            Money.FromMinor(row.TotalMinor, row.Currency)));
        return TypedResults.Ok(new CustomerOrderPageResponse(
            [.. page], rows.Count > limit ? TimeCursor.Encode(rows[limit - 1].PlacedAtUtc, rows[limit - 1].Id) : null));
    }

    /// <summary>The customers whose name or email address has the text in it, or whose phone number has its digits.</summary>
    private static IQueryable<Customer> Matching(IQueryable<Customer> customers, string search) =>
        PhoneSearch.DigitsOf(search) is { } digits
            ? customers.Where(customer =>
                customer.Phone!.Replace(" ", "").Replace("-", "").Replace("(", "").Replace(")", "").Replace(".", "").Contains(digits)
                || customer.Name!.Contains(search) || customer.Email!.Contains(search))
            : customers.Where(customer => customer.Name!.Contains(search) || customer.Email!.Contains(search));

    private static (int Limit, (DateTime AtUtc, Guid Id)? After, Dictionary<string, string[]> Errors) Page(int? limit, string? cursor, string what)
    {
        var errors = new Dictionary<string, string[]>();
        if (limit is < 1 or > MaxLimit)
        {
            errors["limit"] = [$"Ask for 1 to {MaxLimit} {what}."];
        }

        var after = cursor is null ? null : TimeCursor.Decode(cursor);
        if (cursor is not null && after is null)
        {
            errors["cursor"] = ["This isn't a cursor from an earlier page."];
        }

        return (limit ?? DefaultLimit, after, errors);
    }

    private static CustomerResponse ResponseFor(Customer customer) => new(
        customer.Id,
        customer.Name,
        customer.Email,
        customer.Phone,
        customer.MarketingConsent,
        customer.ErasedAtUtc is not null,
        customer.OrderCount,
        customer.OrderCount == 0 ? null : Utc(customer.FirstOrderAtUtc),
        customer.OrderCount == 0 ? null : Utc(customer.LastOrderAtUtc));

    private static DateTimeOffset Utc(DateTime utc) => new(utc, TimeSpan.Zero);

    private static ProblemHttpResult NotFound() => ApiProblems.For(ErrorCatalogue.NotFound, "The restaurant has no customer with this id.");
}

/// <summary>Which of a customer's orders to list.</summary>
internal sealed class CustomerOrderQuery
{
    [FromQuery(Name = "cursor"), Description("The nextCursor of the page before, for the page after it.")]
    public string? Cursor { get; init; }

    [FromQuery(Name = "limit"), Description("Orders a page, 1 to 200; 50 when left out.")]
    public int? Limit { get; init; }
}
