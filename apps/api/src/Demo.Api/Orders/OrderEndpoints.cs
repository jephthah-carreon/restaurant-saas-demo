using System.Buffers.Text;
using System.ComponentModel;
using System.Globalization;
using System.Linq.Expressions;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Demo.Api.Access;
using Demo.Api.Auth;
using Demo.Api.Concurrency;
using Demo.Api.Errors;
using Demo.Api.Idempotency;
using Demo.Api.OpenApi;
using Demo.Api.RateLimiting;
using Demo.Api.Support;
using Demo.Api.Text;
using Demo.Data;
using Demo.Features.Ordering;
using Demo.Platform.Access;
using Demo.Platform.Audit;
using Demo.Platform.Errors;
using Demo.Platform.Monetary;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Demo.Platform.Text;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Orders;

/// <summary>A store's orders for its staff: the lists, one order, and moving it along (D9.4 (5), D5.2).</summary>
internal static partial class OrderEndpoints
{
    private const int DefaultLimit = 50;
    private const int MaxLimit = 200;
    private const int MaxSearchLength = 80;

    /// <summary>More orders than a kitchen can look at; a guard, not a page.</summary>
    private const int KitchenLimit = 200;

    /// <summary>How many of the last paid a kitchen past its limit still gets, so a new order is never hidden by old ones.</summary>
    private const int KitchenNewest = 50;

    /// <summary>How long after a refund was given its failure is brought up on the board. A provider can take 45 days to give up.</summary>
    private const int FailedRefundDays = 60;

    /// <summary>
    /// Money a customer still has to get: a refund failed, and what was given back since doesn't cover its lines and tip. One
    /// made before it was known to fail was for something else.
    /// </summary>
    private static readonly Expression<Func<Order, bool>> _refundFailed = order => order.Refunds.Any(refund =>
        refund.Status == RefundStatus.Failed
        && (refund.Reason == RefundReason.UnusedPayment
            || refund.TipMinor > order.Refunds
                .Where(later => later.Reason != RefundReason.UnusedPayment && later.Status != RefundStatus.Failed && later.CreatedAtUtc > refund.UpdatedAtUtc)
                .Sum(later => later.TipMinor)
            || refund.Lines.Any(line =>
                order.Refunds
                    .Where(later => later.Reason != RefundReason.UnusedPayment && later.Status != RefundStatus.Failed && later.CreatedAtUtc > refund.UpdatedAtUtc)
                    .SelectMany(later => later.Lines)
                    .Where(later => later.OrderLineId == line.OrderLineId)
                    .Sum(later => later.AmountMinor) < line.AmountMinor
                && (line.Quantity == 0
                    || order.Refunds
                        .Where(later => later.Reason != RefundReason.UnusedPayment && later.Status != RefundStatus.Failed && later.CreatedAtUtc > refund.UpdatedAtUtc)
                        .SelectMany(later => later.Lines)
                        .Where(later => later.OrderLineId == line.OrderLineId)
                        .Sum(later => later.Quantity) < line.Quantity))));

    private const string NoPermissionReason = "Your role can't change orders.";
    private const string SupportReason = "This support session can only look.";

    public static void Map(RouteGroupBuilder backoffice)
    {
        var orders = backoffice.MapGroup("/stores/{storeId:guid}/orders")
            .WithTags("Orders")
            .RequirePermission(Permissions.Orders.Read)
            .NeverCached()
            .ProducesProblem(StatusCodes.Status404NotFound);
        orders.MapGet("/", ListAsync)
            .WithSummary("A store's orders")
            .WithDescription("Newest first, 50 a page by default, unpaid and expired ones included. Filter by status, type and trading day, or search by number or customer.")
            .ProducesValidationProblem();
        orders.MapGet("/kitchen", KitchenAsync)
            .ReadsByItself()
            .WithSummary("The orders a store has work on")
            .WithDescription("Paid and not with the customer yet, the first paid first. An order nobody has paid for is never here.");
        orders.MapGet("/unpaid", UnpaidAsync)
            .ReadsByItself()
            .WithSummary("The orders that wait for their payment")
            .WithDescription("Newest first, the first 50. For the board, which reads them by itself; the list above has the rest.");
        orders.MapGet("/{orderId:guid}", GetAsync)
            .WithSummary("One order")
            .WithDescription("What was sold, its payments and every status it had.")
            .ReturnsETag(StatusCodes.Status200OK);
        orders.MapPost("/{orderId:guid}/status", MoveAsync)
            .RequirePermission(Permissions.Orders.Manage)
            .WithSummary("Move an order along")
            .WithDescription("Send the status it should have and the one it had when you looked. A status it has already answers 200. "
                + "A 409 order.moved (someone was first), order.step_refused (that status can't follow) or order.payment_started has where the order is now in order. "
                + "Only an unpaid order can be cancelled here.")
            .ReturnsETag(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        orders.MapPost("/{orderId:guid}/discounts", DiscountAsync)
            .RequirePermission(Permissions.Orders.Discount)
            .RequiresIfMatch()
            .WithSummary("Take something off an unpaid order")
            .WithDescription("Send a percent or an amount, and a reason for the audit log. It comes off the items as they are now, then the tax is worked out again "
                + "and the customer pays the new total. Needs If-Match with the order's ETag. A 409 order.moved (it no longer waits for its payment) or "
                + "order.payment_started has where the order is now in order; checkout.total_too_small means too little would be left to pay by card.")
            .ReturnsETag(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        orders.MapPost("/{orderId:guid}/refunds/preview", PreviewRefundAsync)
            .WithRateLimit(RateLimits.Refunds)
            .RequirePermission(Permissions.Orders.Refund)
            .RequiresIfMatch()
            .WithSummary("See what a refund would give back")
            .WithDescription("Send what you would send to refunds. The answer is what goes back for each line, with its tax, and nothing is changed. "
                + "It refuses what the refund itself would: 409 order.not_refundable or order.step_refused, and 412 when the order changed.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);
        orders.MapPost("/{orderId:guid}/refunds", RefundAsync)
            .WithRateLimit(RateLimits.Refunds)
            .RequirePermission(Permissions.Orders.Refund)
            .RequiresIfMatch()
            .RequiresIdempotencyKey()
            .WithSummary("Give money back")
            .WithDescription("All that is left, some lines or an amount, and the tip apart, with a reason for the audit log. A full refund can cancel an order nobody has started on, also when all of its money went back before. "
                + "Needs If-Match with the order's ETag. The new refund is the last in refunds: pending until the payment provider confirms it, failed when it refused, and then nothing went back. "
                + "A 409 order.not_refundable (nothing was paid, nothing is left, or a provider that isn't in use has the money) or order.step_refused (too late to cancel) has where the order is now in order. Never open to platform support.")
            .ReturnsETag(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);
    }

    private static async Task<Results<Ok<OrderPageResponse>, ValidationProblem, ProblemHttpResult>> ListAsync(
        Guid storeId, [AsParameters] OrderListQuery query, DemoDbContext db, IMemberAccessProvider members, CancellationToken cancellationToken)
    {
        if (await StoreNameAsync(db, await members.GetAsync(cancellationToken), storeId, cancellationToken) is not { } storeName)
        {
            return MemberStores.NotFound();
        }

        var errors = new Dictionary<string, string[]>();
        var statuses = Values<OrderStatus>(query.Status, "status", errors);
        var types = Values<OrderType>(query.Type, "type", errors);
        if (query.Limit is < 1 or > MaxLimit)
        {
            errors["limit"] = [$"Ask for 1 to {MaxLimit} orders."];
        }

        var search = query.Search?.Trim() ?? "";
        if (search.Length > MaxSearchLength)
        {
            errors["search"] = [$"Search for up to {MaxSearchLength} characters."];
        }

        if (query.From > query.To)
        {
            errors["to"] = ["The last day can't be before the first."];
        }

        var after = query.Cursor is null ? null : Decode(query.Cursor);
        if (query.Cursor is not null && after is null)
        {
            errors["cursor"] = ["This isn't a cursor from an earlier page."];
        }

        if (errors.Count > 0)
        {
            return ApiProblems.Validation(errors);
        }

        var orders = db.Orders.Where(order => order.StoreId == storeId);
        orders = statuses.Count == 0 ? orders : orders.Where(order => statuses.Contains(order.Status));
        orders = types.Count == 0 ? orders : orders.Where(order => types.Contains(order.Type));
        orders = query.From is { } from ? orders.Where(order => order.BusinessDate >= from) : orders;
        orders = query.To is { } to ? orders.Where(order => order.BusinessDate <= to) : orders;
        orders = search.Length == 0 ? orders : Matching(orders, search);
        orders = query.RefundFailed == true ? orders.Where(_refundFailed) : orders;
        if (after is var (day, number))
        {
            orders = orders.Where(order => order.BusinessDate < day || (order.BusinessDate == day && order.Number < number));
        }

        var limit = query.Limit ?? DefaultLimit;
        var rows = await orders
            .OrderByDescending(order => order.BusinessDate).ThenByDescending(order => order.Number)
            .Take(limit + 1)
            .Select(order => new
            {
                order.Id,
                order.Number,
                order.BusinessDate,
                order.PlacedAtUtc,
                order.Source,
                order.Type,
                order.Status,
                order.PaymentStatus,
                order.CustomerName,
                IsErased = order.DetailsErasedAtUtc != null,
                order.TableNumber,
                order.PickupAtUtc,
                order.TotalMinor,
                order.Currency,
                order.RowVersion,
            })
            .ToListAsync(cancellationToken);
        var shown = rows.Take(limit).Select(row => row.Id).ToList();
        var failed = await db.Orders.Where(order => shown.Contains(order.Id)).Where(_refundFailed).Select(order => order.Id).ToListAsync(cancellationToken);
        var page = rows.Take(limit).Select(row => new OrderSummaryResponse(
            row.Id,
            row.Number,
            row.BusinessDate,
            Utc(row.PlacedAtUtc),
            row.Source,
            row.Type,
            row.Status,
            row.PaymentStatus,
            failed.Contains(row.Id),
            row.CustomerName,
            row.IsErased,
            row.TableNumber,
            Utc(row.PickupAtUtc),
            Money.FromMinor(row.TotalMinor, row.Currency),
            ETags.For(row.RowVersion))).ToList();
        return TypedResults.Ok(new OrderPageResponse(
            storeId, storeName, page, rows.Count > limit ? Encode(page[^1].BusinessDate, page[^1].Number) : null));
    }

    /// <summary>The orders with this number, or whose customer's phone number, name or email address has the text in it.</summary>
    private static IQueryable<Order> Matching(IQueryable<Order> orders, string search)
    {
        int? number = int.TryParse(search.StartsWith('#') ? search[1..] : search, NumberStyles.None, CultureInfo.InvariantCulture, out var typed) ? typed : null;
        if (PhoneSearch.DigitsOf(search) is { } digits)
        {
            return orders.Where(order => order.Number == number
                || order.CustomerPhone!.Replace(" ", "").Replace("-", "").Replace("(", "").Replace(")", "").Replace(".", "").Contains(digits));
        }

        return number is null
            ? orders.Where(order => order.CustomerName!.Contains(search) || order.CustomerEmail!.Contains(search))
            : orders.Where(order => order.Number == number);
    }

    private static Task<Results<Ok<OrderPageResponse>, ValidationProblem, ProblemHttpResult>> UnpaidAsync(
        Guid storeId, DemoDbContext db, IMemberAccessProvider members, CancellationToken cancellationToken) =>
        ListAsync(storeId, new() { Status = "awaitingPayment" }, db, members, cancellationToken);

    private static async Task<Results<Ok<KitchenResponse>, ProblemHttpResult>> KitchenAsync(
        Guid storeId, DemoDbContext db, IMemberAccessProvider members, TimeProvider time, HttpContext context, CancellationToken cancellationToken)
    {
        var member = await members.GetAsync(cancellationToken);
        if (await StoreNameAsync(db, member, storeId, cancellationToken) is not { } storeName)
        {
            return MemberStores.NotFound();
        }

        var waiting = await db.Orders
            .Where(order => order.StoreId == storeId && OrderSteps.InProgress.Contains(order.Status))
            .OrderBy(order => order.History.Where(step => step.To == OrderStatus.Paid).Min(step => (DateTime?)step.AtUtc) ?? order.PlacedAtUtc).ThenBy(order => order.Id)
            .Select(order => order.Id)
            .ToListAsync(cancellationToken);
        var hasMore = waiting.Count > KitchenLimit + KitchenNewest;
        var shown = hasMore ? [.. waiting.Take(KitchenLimit), .. waiting.TakeLast(KitchenNewest)] : waiting;
        var orders = await db.Orders
            .Where(order => shown.Contains(order.Id) && OrderSteps.InProgress.Contains(order.Status))
            .Include(order => order.History)
            .Include(order => order.Lines.Where(line => _toMake.Contains(line.Kind))).ThenInclude(line => line.Options)
            .Include(order => order.Refunds).ThenInclude(refund => refund.Lines)
            .AsSplitQuery()
            .ToDictionaryAsync(order => order.Id, cancellationToken);
        var since = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime).AddDays(-FailedRefundDays);
        var failedRefunds = await db.Orders
            .Where(order => order.StoreId == storeId && order.Refunds.Any(refund => refund.BusinessDate >= since && refund.Status == RefundStatus.Failed))
            .CountAsync(_refundFailed, cancellationToken);
        var reason = ReadOnlyReason(member, context);
        return TypedResults.Ok(new KitchenResponse(
            storeId, storeName, reason is null, reason, [.. shown.Where(orders.ContainsKey).Select(id => ToKitchen(orders[id]))], hasMore, failedRefunds));
    }

    private static readonly OrderLineKind[] _toMake = [OrderLineKind.Item, OrderLineKind.Combo, OrderLineKind.ComboPart];

    private static async Task<Results<Ok<OrderResponse>, ProblemHttpResult>> GetAsync(
        Guid storeId, Guid orderId, DemoDbContext db, IMemberAccessProvider members, HttpContext context, CancellationToken cancellationToken)
    {
        if (await ReadAsync(storeId, orderId, db, await members.GetAsync(cancellationToken), context, cancellationToken) is not { } order)
        {
            return NotFound();
        }

        context.Response.Headers.ETag = order.Etag;
        return TypedResults.Ok(order);
    }

    private static async Task<Results<Ok<OrderResponse>, ValidationProblem, ProblemHttpResult>> MoveAsync(
        Guid storeId,
        Guid orderId,
        OrderStatusRequest request,
        DemoDbContext db,
        OrderDesk desk,
        IMemberAccessProvider members,
        IHostApplicationLifetime host,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var member = await members.GetAsync(cancellationToken);
        if (await StoreNameAsync(db, member, storeId, cancellationToken) is null
            || !await db.Orders.AnyAsync(order => order.Id == orderId && order.StoreId == storeId, cancellationToken))
        {
            return NotFound();
        }

        if (request is not { Status: { } to, ExpectedStatus: { } expected })
        {
            var errors = new Dictionary<string, string[]>();
            if (request.Status is null)
            {
                errors[nameof(request.Status)] = ["Choose the status the order should have."];
            }

            if (request.ExpectedStatus is null)
            {
                errors[nameof(request.ExpectedStatus)] = ["Send the status the order had when you looked."];
            }

            return ApiProblems.Validation(errors);
        }

        var outcome = await desk.MoveAsync(storeId, orderId, to, expected, host.ApplicationStopping);
        if (await ReadAsync(storeId, orderId, db, member, context, cancellationToken) is not { } order)
        {
            return NotFound();
        }

        switch (outcome)
        {
            case OrderMoveOutcome.Moved or OrderMoveOutcome.AlreadyThere:
                context.Response.Headers.ETag = order.Etag;
                return TypedResults.Ok(order);
            case OrderMoveOutcome.MovedMeanwhile:
                return Refused(ErrorCatalogue.OrderMoved, "Someone moved this order before you.");
            case OrderMoveOutcome.NotAllowed when to == OrderStatus.Cancelled && order.PaymentStatus != PaymentStatus.Unpaid:
                return Refused(ErrorCatalogue.OrderStepRefused, "A paid order can't be cancelled without giving the money back.");
            case OrderMoveOutcome.NotAllowed:
                return Refused(ErrorCatalogue.OrderStepRefused, "An order can't go to that status from the one it has.");
            case OrderMoveOutcome.PaymentStarted:
                return Refused(ErrorCatalogue.OrderPaymentStarted, "The customer has paid, or is paying right now, so it can't be cancelled as unpaid.");
            case OrderMoveOutcome.PaymentUnavailable:
                return Refused(ErrorCatalogue.CheckoutPaymentUnavailable, "The payment couldn't be stopped, so the order stays. Try again.");
            default:
                return NotFound();
        }

        ProblemHttpResult Refused(ErrorDefinition error, string detail) => ApiProblems.For(
            error, detail, [new("order", StandingOf(order))]);
    }

    private static async Task<Results<Ok<OrderResponse>, ValidationProblem, ProblemHttpResult>> DiscountAsync(
        Guid storeId,
        Guid orderId,
        OrderDiscountRequest request,
        DemoDbContext db,
        OrderDesk desk,
        IMemberAccessProvider members,
        ITextFilter filter,
        IHostApplicationLifetime host,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var member = await members.GetAsync(cancellationToken);
        if (await ReadAsync(storeId, orderId, db, member, context, cancellationToken) is not { } order)
        {
            return NotFound();
        }

        var (discount, errors) = Read(request, order.Total.Currency, await FilterAsync(db, storeId, filter, cancellationToken));
        if (discount is null)
        {
            return ApiProblems.Validation(errors);
        }

        var (kind, version) = ETags.ReadIfMatch(context.Request);
        if (kind == IfMatchKind.Missing)
        {
            return ApiProblems.For(ErrorCatalogue.PreconditionRequired, "Send the order's ETag in If-Match.");
        }

        var outcome = await desk.DiscountAsync(storeId, orderId, version, discount, host.ApplicationStopping);
        order = await ReadAsync(storeId, orderId, db, member, context, cancellationToken) ?? order;
        switch (outcome)
        {
            case StaffDiscountOutcome.Given:
                context.Response.Headers.ETag = order.Etag;
                return TypedResults.Ok(order);
            case StaffDiscountOutcome.ChangedMeanwhile:
                return ApiProblems.For(ErrorCatalogue.PreconditionFailed, "The order changed since you opened it. Look at it again before you take something off.");
            case StaffDiscountOutcome.NotUnpaid:
                return Refused(ErrorCatalogue.OrderMoved, "This order no longer waits for its payment, so its price stays.");
            case StaffDiscountOutcome.PaymentStarted:
                return Refused(ErrorCatalogue.OrderPaymentStarted, "The customer has paid, or is paying right now, so the price stays.");
            case StaffDiscountOutcome.AmountNotPossible:
                var left = order.Subtotal - order.Discount;
                return ApiProblems.Validation(
                    request.Percent is null ? nameof(request.AmountOff) : nameof(request.Percent),
                    [string.Create(CultureInfo.InvariantCulture, $"The items come to {left.Amount:0.00} {left.Currency} now, so take off between 0.01 and that.")]);
            case StaffDiscountOutcome.TotalTooSmall:
                return ApiProblems.For(ErrorCatalogue.CheckoutTotalTooSmall, "Too little would be left to pay by card. Take less off.");
            case StaffDiscountOutcome.PaymentUnavailable:
                return ApiProblems.For(ErrorCatalogue.CheckoutPaymentUnavailable, "The payment couldn't be changed, so the price stays. Try again.");
            default:
                return NotFound();
        }

        ProblemHttpResult Refused(ErrorDefinition error, string detail) => ApiProblems.For(error, detail, [new("order", StandingOf(order))]);
    }

    /// <param name="request">What was sent.</param>
    /// <param name="currency">The order's currency.</param>
    /// <param name="filter">Checks a reason that other visitors can read; <see langword="null"/> for a restaurant of the visitor's own.</param>
    private static (StaffDiscount? Discount, Dictionary<string, string[]> Errors) Read(OrderDiscountRequest request, string currency, ITextFilter? filter)
    {
        var errors = new Dictionary<string, string[]>();
        if (request.Percent is null == request.AmountOff is null)
        {
            errors[nameof(request.Percent)] = ["Send a percent or an amount."];
        }
        else if (request.Percent is < 1 or > 100)
        {
            errors[nameof(request.Percent)] = ["Enter a whole number from 1 to 100."];
        }
        else if (request.AmountOff is { } amount && (amount.Currency != currency || amount.Minor < 1))
        {
            errors[nameof(request.AmountOff)] = [$"Enter an amount from 0.01 in {currency}."];
        }

        var (reason, unfit) = ReadText(request.Reason, "a reason", filter);
        if (unfit is not null)
        {
            errors[nameof(request.Reason)] = [unfit];
        }

        return (errors.Count > 0 ? null : new(request.Percent, request.AmountOff, reason), errors);
    }

    private static Task<Results<Ok<OrderRefundPreviewResponse>, ValidationProblem, ProblemHttpResult>> PreviewRefundAsync(
        Guid storeId,
        Guid orderId,
        OrderRefundRequest request,
        DemoDbContext db,
        RefundDesk desk,
        IMemberAccessProvider members,
        ITextFilter filter,
        HttpContext context,
        CancellationToken cancellationToken) => AnswerRefundAsync(
            storeId, orderId, request, db, members, filter, context,
            (version, refund) => desk.PreviewAsync(storeId, orderId, version, refund, cancellationToken),
            (order, plan) =>
            {
                return new OrderRefundPreviewResponse(
                    Of(plan.AmountMinor), Of(plan.TaxMinor), Of(plan.TipMinor), ToResponse(plan.Lines, order.Lines.Select(line => (line.Id, line.ParentLineId)), order.Total.Currency));

                Money Of(long minor) => Money.FromMinor(minor, order.Total.Currency);
            },
            cancellationToken);

    private static Task<Results<Ok<OrderResponse>, ValidationProblem, ProblemHttpResult>> RefundAsync(
        Guid storeId,
        Guid orderId,
        OrderRefundRequest request,
        DemoDbContext db,
        RefundDesk desk,
        IMemberAccessProvider members,
        ITextFilter filter,
        IHostApplicationLifetime host,
        HttpContext context,
        CancellationToken cancellationToken) => AnswerRefundAsync(
            storeId, orderId, request, db, members, filter, context,
            (version, refund) => desk.RefundAsync(storeId, orderId, version, refund, host.ApplicationStopping),
            (order, _) =>
            {
                context.Response.Headers.ETag = order.Etag;
                return order;
            },
            cancellationToken);

    /// <summary>Checks what was sent, has <paramref name="act"/> do it or work it out, and says what became of it.</summary>
    private static async Task<Results<Ok<T>, ValidationProblem, ProblemHttpResult>> AnswerRefundAsync<T>(
        Guid storeId,
        Guid orderId,
        OrderRefundRequest request,
        DemoDbContext db,
        IMemberAccessProvider members,
        ITextFilter filter,
        HttpContext context,
        Func<ReadOnlyMemory<byte>, StaffRefund, Task<StaffRefundResult>> act,
        Func<OrderResponse, RefundPlan, T> answer,
        CancellationToken cancellationToken)
    {
        var member = await members.GetAsync(cancellationToken);
        if (await ReadAsync(storeId, orderId, db, member, context, cancellationToken) is not { } order)
        {
            return NotFound();
        }

        var (refund, errors) = Read(request, order.Total.Currency, await FilterAsync(db, storeId, filter, cancellationToken));
        if (refund is null)
        {
            return ApiProblems.Validation(errors);
        }

        var (kind, version) = ETags.ReadIfMatch(context.Request);
        if (kind == IfMatchKind.Missing)
        {
            return ApiProblems.For(ErrorCatalogue.PreconditionRequired, "Send the order's ETag in If-Match.");
        }

        var (outcome, left, plan) = await act(version, refund);
        order = await ReadAsync(storeId, orderId, db, member, context, CancellationToken.None) ?? order;
        return outcome switch
        {
            StaffRefundOutcome.Made => TypedResults.Ok(answer(order, plan!)),
            StaffRefundOutcome.ChangedMeanwhile => ApiProblems.For(
                ErrorCatalogue.PreconditionFailed, "The order changed since you opened it. Look at it again before you give money back."),
            StaffRefundOutcome.NothingToGiveBack => Refused(ErrorCatalogue.OrderNotRefundable, "Nothing was paid for this order, or all of it went back."),
            StaffRefundOutcome.OtherProvider => Refused(ErrorCatalogue.OrderNotRefundable, "Another payment provider took this payment, so give it back there."),
            StaffRefundOutcome.AlreadyStarted => Refused(ErrorCatalogue.OrderStepRefused, "This order can't be cancelled any more. You can still give the money back."),
            StaffRefundOutcome.LinesNotPossible => ApiProblems.Validation(nameof(request.Lines), ["Choose lines of this order, and no more of each than is left."]),
            StaffRefundOutcome.AmountNotPossible => ApiProblems.Validation(nameof(request.Amount), [UpTo(left!.AmountMinor)]),
            StaffRefundOutcome.TipNotPossible => ApiProblems.Validation(nameof(request.Tip), [UpTo(left!.TipMinor)]),
            _ => NotFound(),
        };

        ProblemHttpResult Refused(ErrorDefinition error, string detail) => ApiProblems.For(error, detail, [new("order", StandingOf(order))]);

        string UpTo(long minor) => string.Create(
            CultureInfo.InvariantCulture, $"Up to {Money.FromMinor(minor, order.Total.Currency).Amount:0.00} {order.Total.Currency} can still go back.");
    }

    private static (StaffRefund? Refund, Dictionary<string, string[]> Errors) Read(OrderRefundRequest request, string currency, ITextFilter? filter)
    {
        var errors = new Dictionary<string, string[]>();
        var lines = request.Lines ?? [];
        var tip = request.Tip?.Minor ?? 0;
        if (request.Kind is null)
        {
            errors[nameof(request.Kind)] = ["Choose full, lines or amount."];
        }

        if (request.Kind == RefundKind.Lines ? lines.Count == 0 && tip == 0 : lines.Count > 0)
        {
            errors[nameof(request.Lines)] = ["Choose at least one line, and only when you give back lines."];
        }
        else if (lines.Any(line => line is null) || lines.DistinctBy(line => line.LineId).Count() < lines.Count)
        {
            errors[nameof(request.Lines)] = ["Send each line once."];
        }

        if (request.Kind == RefundKind.Amount ? request.Amount is null && tip == 0 : request.Amount is not null)
        {
            errors[nameof(request.Amount)] = ["Enter an amount, and only when you give back an amount."];
        }
        else if (request.Amount is { } amount && (amount.Currency != currency || amount.Minor < 1))
        {
            errors[nameof(request.Amount)] = [$"Enter an amount from 0.01 in {currency}."];
        }

        if (request.Tip is { } part && (request.Kind == RefundKind.Full || part.Currency != currency || part.Minor < 0))
        {
            errors[nameof(request.Tip)] = [$"Enter an amount in {currency}, and leave it out of a full refund, which has the tip in it."];
        }

        if (request.Reason is null or RefundReason.UnusedPayment)
        {
            errors[nameof(request.Reason)] = ["Choose why the money goes back."];
        }

        if (request.CancelOrder && request.Kind != RefundKind.Full)
        {
            errors[nameof(request.CancelOrder)] = ["Cancelling gives everything back, so send full."];
        }

        var (note, unfit) = string.IsNullOrWhiteSpace(request.Note) ? (null, null) : ReadText(request.Note, "a note", filter);
        if (unfit is not null)
        {
            errors[nameof(request.Note)] = [unfit];
        }

        return errors.Count > 0
            ? (null, errors)
            : (new(
                request.Kind!.Value,
                lines.ToDictionary(line => line.LineId, line => line.Quantity),
                request.Amount?.Minor ?? 0,
                tip,
                request.Reason!.Value,
                note,
                request.CancelOrder), errors);
    }

    /// <summary>The filter for text that other visitors can read; <see langword="null"/> for a restaurant of the visitor's own.</summary>
    private static async Task<ITextFilter?> FilterAsync(DemoDbContext db, Guid storeId, ITextFilter filter, CancellationToken cancellationToken) =>
        await db.Tenants.Where(tenant => db.Stores.Any(store => store.Id == storeId && store.TenantId == tenant.Id))
            .Select(tenant => tenant.IsSeeded).SingleAsync(cancellationToken) ? filter : null;

    /// <summary>One line of up to <see cref="SharedText.MaxNoteLength"/> characters, or what is wrong with it.</summary>
    private static (string Text, string? Error) ReadText(string? sent, string what, ITextFilter? filter)
    {
        var text = sent?.Trim() ?? "";
        return !OneLine().IsMatch(text) ? (text, TextRules.OneLineError)
            : filter is not null ? SharedText.Check(filter, text, what, SharedText.MaxNoteLength)
            : (text, text.Length is 0 or > SharedText.MaxNoteLength ? $"Enter {what} of up to {SharedText.MaxNoteLength} characters." : null);
    }

    [GeneratedRegex($"^{TextRules.OneLine}\\z")]
    private static partial Regex OneLine();

    private static OrderStandingResponse StandingOf(OrderResponse order) => order.History is [.., var last]
        ? new(order.Status, last.At, last.ActorName, order.Etag)
        : new(order.Status, order.PlacedAt, null, order.Etag);

    private static async Task<OrderResponse?> ReadAsync(
        Guid storeId, Guid orderId, DemoDbContext db, MemberAccess? member, HttpContext context, CancellationToken cancellationToken)
    {
        if (await StoreNameAsync(db, member, storeId, cancellationToken) is not { } storeName)
        {
            return null;
        }

        var order = await db.Orders.AsNoTracking()
            .Include(row => row.Lines).ThenInclude(line => line.Options)
            .Include(row => row.Taxes)
            .Include(row => row.Discounts)
            .Include(row => row.Payments)
            .Include(row => row.Refunds).ThenInclude(refund => refund.Lines)
            .Include(row => row.History)
            .AsSplitQuery()
            .SingleOrDefaultAsync(row => row.Id == orderId && row.StoreId == storeId, cancellationToken);
        if (order is null)
        {
            return null;
        }

        var staff = order.History.Where(step => step.ActorType == ActorType.StaffMember).Select(step => step.ActorId)
            .Concat(order.Refunds.Select(refund => refund.CreatedBy)).OfType<Guid>().Distinct().ToList();
        // People who left the restaurant still did what they did.
        var names = staff.Count == 0
            ? []
            : await db.Memberships.IncludeArchived().Where(row => staff.Contains(row.Id)).ToDictionaryAsync(row => row.Id, row => row.DisplayName, cancellationToken);
        var reason = ReadOnlyReason(member, context);
        return new OrderResponse(
            order.Id,
            storeId,
            storeName,
            order.Number,
            order.BusinessDate,
            Utc(order.PlacedAtUtc),
            order.Source,
            order.Type,
            order.Status,
            order.PaymentStatus,
            Utc(order.PickupAtUtc),
            order.TableNumber,
            new(order.CustomerName, order.CustomerEmail, order.CustomerPhone),
            order.Type == OrderType.Delivery
                ? new(order.AddressLine1, order.AddressLine2, order.AddressCity, order.AddressRegion, order.AddressPostalCode)
                : null,
            order.Instructions,
            order.DetailsErasedAtUtc is not null,
            [.. order.Lines.OrderBy(line => line.SortOrder).Select(line => new OrderLineResponse(
                line.Id,
                line.Kind,
                line.ParentLineId,
                line.Name,
                line.Quantity,
                Options(line),
                Of(order.WholeOf(line, row => row.UnitPriceMinor)),
                Of(order.WholeOf(line, row => row.TotalMinor)),
                Of(order.WholeOf(line, row => row.DiscountMinor))))],
            [.. order.Discounts.OrderBy(discount => discount.CreatedAtUtc).Select(discount =>
                new OrderDiscountResponse(discount.Kind, discount.Code, discount.Reason, Of(discount.AmountMinor)))],
            [.. order.Taxes.OrderBy(tax => tax.SortOrder).Select(tax => new OrderTaxResponse(tax.Name, tax.Rate, Of(tax.TaxMinor)))],
            order.PricesIncludeTax,
            Of(order.SubtotalMinor),
            Of(order.ChargesMinor),
            Of(order.DiscountMinor),
            Of(order.TaxMinor),
            Of(order.TipMinor),
            Of(order.TotalMinor),
            Of(order.RefundedMinor),
            [.. order.Refunds.OrderBy(refund => refund.CreatedAtUtc).Select(refund => new OrderRefundResponse(
                refund.Id,
                refund.Status,
                Of(refund.AmountMinor),
                Of(refund.TaxMinor),
                Of(refund.TipMinor),
                refund.Reason,
                refund.Note,
                Utc(refund.CreatedAtUtc),
                refund.CreatedBy is { } by ? names.GetValueOrDefault(by) : null,
                ToResponse(refund.Lines, order.Lines.OrderBy(line => line.SortOrder).Select(line => (line.Id, line.ParentLineId)), order.Currency)))],
            [.. order.Payments.OrderBy(payment => payment.CreatedAtUtc).Select(payment => new OrderPaymentResponse(
                payment.Status, Of(payment.AmountMinor), payment.Method, payment.CardBrand, payment.CardLast4, Utc(payment.PaidAtUtc)))],
            [.. order.History.OrderBy(step => step.AtUtc).ThenBy(step => step.From is null ? 0 : 1).Select(step => new OrderStepResponse(
                step.To, Utc(step.AtUtc), step.ActorType, NameOf(step)))],
            OrderSteps.After(order.Status, order.Type),
            reason is null,
            reason,
            order.Status == OrderStatus.AwaitingPayment && order.SubtotalMinor > order.DiscountMinor
                && member?.Has(Permissions.Orders.Discount) == true && SupportAuthentication.Visit(context) is not { ChangesAllowed: false },
            order.PaymentStatus != PaymentStatus.Unpaid && order.RefundedMinor < order.TotalMinor && member?.Has(Permissions.Orders.Refund) == true,
            order.Status == OrderStatus.Paid && member?.Has(Permissions.Orders.Refund) == true,
            ETags.For(order.RowVersion));

        Money Of(long minor) => Money.FromMinor(minor, order.Currency);

        string? NameOf(OrderStatusChange step) => step.ActorType switch
        {
            ActorType.StaffMember when step.ActorId is { } id => names.GetValueOrDefault(id),
            ActorType.PlatformStaff => SupportAccess.RoleName,
            _ => null,
        };
    }

    /// <summary>The lines of a refund, in the order's order; a combo that went back is worth all of its parts that went back.</summary>
    private static IReadOnlyList<OrderRefundLineResponse> ToResponse(
        IReadOnlyList<RefundLine> lines, IEnumerable<(Guid Id, Guid? ParentLineId)> ofOrder, string currency)
    {
        var backs = ofOrder.Join(lines, line => line.Id, back => back.OrderLineId, (line, back) => (line.ParentLineId, Back: back)).ToList();
        return
        [
            .. backs.Select(line => new OrderRefundLineResponse(
                line.Back.OrderLineId,
                line.Back.Quantity,
                Money.FromMinor(
                    line.Back.AmountMinor + backs.Where(part => part.ParentLineId == line.Back.OrderLineId).Sum(part => part.Back.AmountMinor), currency))),
        ];
    }

    private static KitchenOrderResponse ToKitchen(Order order)
    {
        var steps = order.History.OrderBy(step => step.AtUtc).ToList();
        var givenBack = OrderRefunding.GivenBack(order);
        return new(
            order.Id,
            order.Number,
            order.Source,
            order.Type,
            order.Status,
            Utc(order.PlacedAtUtc),
            Utc(steps.Find(step => step.To == OrderStatus.Paid)?.AtUtc ?? order.PlacedAtUtc),
            Utc(steps.FindLast(step => step.To == order.Status)?.AtUtc ?? order.PlacedAtUtc),
            Utc(order.PickupAtUtc),
            order.CustomerName,
            order.TableNumber,
            order.Instructions,
            [.. order.Lines.OrderBy(line => line.SortOrder).Select(line =>
                new KitchenLineResponse(line.Id, line.Kind, line.ParentLineId, line.Name, line.Quantity, givenBack.GetValueOrDefault(line.Id), Options(line)))],
            OrderSteps.After(order.Status, order.Type),
            ETags.For(order.RowVersion));
    }

    private static List<string> Options(OrderLine line) => [.. line.Options.OrderBy(option => option.SortOrder).Select(option => option.Name)];

    private static string? ReadOnlyReason(MemberAccess? member, HttpContext context) =>
        SupportAuthentication.Visit(context) is { ChangesAllowed: false } ? SupportReason
        : member?.Has(Permissions.Orders.Manage) != true ? NoPermissionReason
        : null;

    private static Task<string?> StoreNameAsync(DemoDbContext db, MemberAccess? member, Guid storeId, CancellationToken cancellationToken) =>
        db.StoresOf(member).Where(store => store.Id == storeId).Select(store => store.Name).SingleOrDefaultAsync(cancellationToken);

    private static ProblemHttpResult NotFound() => ApiProblems.For(ErrorCatalogue.NotFound, "This store has no order with this id.");

    private static DateTimeOffset Utc(DateTime utc) => new(utc, TimeSpan.Zero);

    private static DateTimeOffset? Utc(DateTime? utc) => utc is { } at ? Utc(at) : null;

    /// <summary>A comma list of an enum's names, as the API writes them.</summary>
    private static List<TEnum> Values<TEnum>(string? list, string field, Dictionary<string, string[]> errors)
        where TEnum : struct, Enum
    {
        var names = Enum.GetValues<TEnum>().ToDictionary(value => JsonNamingPolicy.CamelCase.ConvertName(value.ToString()), StringComparer.Ordinal);
        var asked = (list ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (asked.Any(name => !names.ContainsKey(name)))
        {
            errors[field] = [$"Use one or more of {string.Join(", ", names.Keys)}."];
            return [];
        }

        return [.. asked.Select(name => names[name]).Distinct()];
    }

    private static string Encode(DateOnly day, int number) =>
        Base64Url.EncodeToString(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{day:yyyyMMdd}:{number}")));

    private static (DateOnly Day, int Number)? Decode(string cursor)
    {
        try
        {
            var parts = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(cursor)).Split(':');
            return parts.Length == 2
                && DateOnly.TryParseExact(parts[0], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
                && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                    ? (day, number)
                    : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}

/// <summary>Filters and paging for a store's orders. Every filter is optional; they combine with AND.</summary>
public sealed record OrderListQuery
{
    /// <summary>An order number, or part of a customer's name, email address or phone number.</summary>
    [FromQuery(Name = "search"), Description("An order number such as 12 or #12, or part of the customer's name, email address or, from four digits, phone number. Up to 80 characters.")]
    public string? Search { get; init; }

    /// <summary>Only orders with one of these statuses, separated by commas.</summary>
    [FromQuery(Name = "status"), Description("Only orders with one of these statuses, separated by commas, such as paid,preparing.")]
    public string? Status { get; init; }

    /// <summary>Only orders of these types, separated by commas.</summary>
    [FromQuery(Name = "type"), Description("Only orders of these types, separated by commas, such as pickup,delivery.")]
    public string? Type { get; init; }

    /// <summary>The first trading day.</summary>
    [FromQuery(Name = "from"), Description("The first trading day.")]
    public DateOnly? From { get; init; }

    /// <summary>The last trading day.</summary>
    [FromQuery(Name = "to"), Description("The last trading day, itself included.")]
    public DateOnly? To { get; init; }

    /// <summary>Only orders with a refund that failed and that no later one took the place of.</summary>
    [FromQuery(Name = "refundFailed"), Description("Pass true for only the orders with a refund that failed, where the customer still has to get the money.")]
    public bool? RefundFailed { get; init; }

    /// <summary>The <c>nextCursor</c> of the page before, for the page after it.</summary>
    [FromQuery(Name = "cursor"), Description("The nextCursor of the page before, for the page after it.")]
    public string? Cursor { get; init; }

    /// <summary>Orders a page, 1 to 200; 50 when left out.</summary>
    [FromQuery(Name = "limit"), Description("Orders a page, 1 to 200; 50 when left out.")]
    public int? Limit { get; init; }
}
