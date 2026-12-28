using Demo.Data;
using Demo.Data.Customers;
using Demo.Data.Payments;
using Demo.Platform.Audit;
using Demo.Platform.Identity;
using Demo.Platform.Monetary;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Demo.Platform.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Demo.Features.Ordering;

/// <summary>Who ordered.</summary>
public sealed record CheckoutContact(string Name, string Email, string Phone);

/// <summary>Where a delivery goes.</summary>
public sealed record DeliveryAddress(string Line1, string? Line2, string City, string Region, string PostalCode);

/// <summary>What a customer sends to pay.</summary>
/// <param name="Key">Names the attempt: the same one sent again never leaves two orders.</param>
/// <param name="Cart">What they want.</param>
/// <param name="Total">The total they saw.</param>
/// <param name="Contact">Who they are.</param>
/// <param name="Address">Where it goes; only for a delivery.</param>
/// <param name="Instructions">What they ask of the kitchen or the courier.</param>
/// <param name="Replaces">The token of the unpaid order that this one takes the place of.</param>
/// <param name="ReplacesAttempt">The key of an attempt that was never answered, which this one takes the place of.</param>
/// <param name="TableNumber">The table to bring it to; only for dine-in.</param>
public sealed record CheckoutRequest(
    Guid Key,
    Cart Cart,
    Money Total,
    CheckoutContact Contact,
    DeliveryAddress? Address,
    string? Instructions,
    string? Replaces,
    Guid? ReplacesAttempt = null,
    string? TableNumber = null);

/// <summary>How an attempt to order ended.</summary>
public enum CheckoutOutcome
{
    Placed,

    /// <summary>Something in the cart, or the store itself, stops it; the quote says what.</summary>
    NotOrderable,

    TotalChanged,
    PickupTimeGone,

    /// <summary>The order it would replace is paid or being paid.</summary>
    AlreadyPaid,

    TotalTooSmall,
    PaymentUnavailable,

    /// <summary>A visitor's demo restaurant has had all the orders it takes in a day.</summary>
    LimitReached,

    /// <summary>Another request changed the same orders at the same moment.</summary>
    Interrupted,
}

/// <param name="Outcome">How it ended.</param>
/// <param name="Quote">The cart at the store's prices now.</param>
/// <param name="Placed">The order; only when it was placed.</param>
public sealed record CheckoutResult(CheckoutOutcome Outcome, PricedOrder Quote, PlacedOrder? Placed = null);

/// <param name="Number">What people call it by today.</param>
/// <param name="Token">Opens the order for whoever holds it. Only its hash is stored.</param>
/// <param name="Payment">What the browser needs to pay.</param>
public sealed record PlacedOrder(int Number, string Token, ProviderPayment Payment)
{
    public override string ToString() => $"{nameof(PlacedOrder)} {Number}";
}

/// <summary>Turns a cart into an order that waits for its payment (D10.3 (3), (7)).</summary>
public sealed partial class Checkout(
    DemoDbContext db, OrderPricer pricer, PromoCodeUses promos, IPaymentGateway gateway, TimeProvider time, ILogger<Checkout> logger)
{
    /// <summary>How many orders a visitor's own demo restaurant takes in a day (D21.2 (5)). A few more can come in at the same moment.</summary>
    public const int VisitorOrdersPerDay = 500;

    /// <summary>Who takes the payments, one of <see cref="PaymentProviders"/>.</summary>
    public string Provider => gateway.Provider;

    public async Task<CheckoutResult> PlaceAsync(Store store, StoreTerms terms, CheckoutRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(terms);
        ArgumentNullException.ThrowIfNull(request);
        var utc = time.GetUtcNow().UtcDateTime;
        // Priced, like the pickup time below, as if the orders being replaced were gone.
        var earlier = await EarlierOrdersAsync(request, cancellationToken);
        IReadOnlyList<Guid> replaced = [.. earlier.Select(order => order.Id)];
        var quote = await PriceAsync(store, terms, request.Cart, utc, replaced, cancellationToken);
        if (!quote.CanBePlaced)
        {
            return new(CheckoutOutcome.NotOrderable, quote);
        }

        if (quote.Total != request.Total)
        {
            return new(CheckoutOutcome.TotalChanged, quote);
        }

        if (!SmallestCharge.Allows(quote.Total))
        {
            return new(CheckoutOutcome.TotalTooSmall, quote);
        }

        if (earlier.Exists(order => order.Status is not OrderStatus.AwaitingPayment))
        {
            return new(CheckoutOutcome.AlreadyPaid, quote);
        }

        // Looked at before anything is cancelled, as if the orders being replaced were gone.
        if (!await HasRoomAsync(store, terms, request.Cart, utc, replaced, cancellationToken))
        {
            return new(CheckoutOutcome.PickupTimeGone, quote);
        }

        if (await IsFullAsync(store.TenantId, utc, cancellationToken))
        {
            return new(CheckoutOutcome.LimitReached, quote);
        }

        var account = await db.PaymentAccountOfAsync(store.TenantId, cancellationToken);
        try
        {
            if (await gateway.StopAsync(account, earlier.SelectMany(order => order.Payments), cancellationToken) is not null)
            {
                return new(CheckoutOutcome.AlreadyPaid, quote);
            }

            return await PlaceAsync(store, terms, request, quote, earlier, account, utc, cancellationToken);
        }
        catch (PaymentProviderException exception)
        {
            LogPaymentFailed(logger, exception.Reason, exception.Message);
            return new(CheckoutOutcome.PaymentUnavailable, quote);
        }
        catch (Exception exception) when (exception.IsLostRace() || IsSameRequest(exception))
        {
            return new(CheckoutOutcome.Interrupted, quote);
        }
    }

    private async Task<CheckoutResult> PlaceAsync(
        Store store,
        StoreTerms terms,
        CheckoutRequest request,
        PricedOrder quote,
        List<Order> earlier,
        PaymentAccount account,
        DateTime utc,
        CancellationToken cancellationToken)
    {
        var (token, tokenHash) = AccountTokens.New();
        Order order;
        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            var number = await db.NextOrderNumberAsync(store.Id, store.TradingDayAt(utc).BusinessDate, cancellationToken);
            // Found, or its lock taken, before the first save: that save locks the audit log, which always comes last.
            var customerId = await FindCustomerAsync(store.TenantId, request.Contact, cancellationToken);
            if (quote.Promo?.PromoCodeId is { } promoCodeId)
            {
                await promos.LockAsync(promoCodeId, cancellationToken);
            }

            earlier.ForEach(old => old.CancelUnpaid(utc, ActorType.Customer));
            await db.SaveChangesAsync(cancellationToken);
            if (!await HasRoomAsync(store, terms, request.Cart, utc, [], cancellationToken))
            {
                // Someone took the time just now. The earlier order stays cancelled, since its payment is.
                await transaction.CommitAsync(cancellationToken);
                return new(CheckoutOutcome.PickupTimeGone, quote);
            }

            if (quote.Promo is not null)
            {
                // Its last use can have gone just now, or its discount changed.
                var now = await PriceAsync(store, terms, request.Cart, utc, [], cancellationToken);
                if (!now.CanBePlaced || now.Total != quote.Total)
                {
                    await transaction.CommitAsync(cancellationToken);
                    return new(now.CanBePlaced ? CheckoutOutcome.TotalChanged : CheckoutOutcome.NotOrderable, now);
                }
            }

            order = OrderSnapshot.Of(store, terms, request.Cart, quote, number, utc);
            order.CheckoutKey = request.Key;
            order.TrackingTokenHash = tokenHash;
            order.CustomerId = customerId ?? AddCustomer(request.Contact, utc);
            order.CustomerName = request.Contact.Name;
            order.CustomerEmail = request.Contact.Email;
            order.CustomerPhone = request.Contact.Phone;
            order.Instructions = request.Instructions;
            order.TableNumber = request.TableNumber;
            order.AddressLine1 = request.Address?.Line1;
            order.AddressLine2 = request.Address?.Line2;
            order.AddressCity = request.Address?.City;
            order.AddressRegion = request.Address?.Region;
            order.AddressPostalCode = request.Address?.PostalCode;
            order.Payments.Add(new() { Provider = gateway.Provider, AmountMinor = order.TotalMinor });
            db.Orders.Add(order);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        // Not inside the transaction: the provider can take seconds, and every other order of the store waits for it.
        return await StartPaymentAsync(order, token, quote, account, cancellationToken);
    }

    private async Task<PricedOrder> PriceAsync(
        Store store, StoreTerms terms, Cart cart, DateTime utc, IReadOnlyList<Guid> ignoring, CancellationToken cancellationToken) =>
        await pricer.PriceAsync(terms, cart, await promos.FindAsync(store, terms, cart.PromoCode, utc, ignoring, cancellationToken), cancellationToken);

    private async Task<CheckoutResult> StartPaymentAsync(
        Order order, string token, PricedOrder quote, PaymentAccount account, CancellationToken cancellationToken)
    {
        var payment = order.Payments[0];
        ProviderPayment started;
        try
        {
            started = await gateway.StartAsync(account, new(payment.Id, order.Id, order.TenantId, quote.Total), cancellationToken);
        }
        catch (PaymentProviderException exception)
        {
            LogPaymentFailed(logger, exception.Reason, exception.Message);
            // Nobody was given the means to pay it, so it can go even when the provider may have made it.
            order.CancelUnpaid(time.GetUtcNow().UtcDateTime, ActorType.System);
            await db.SaveChangesAsync(cancellationToken);
            return new(exception.Reason == PaymentFailure.AmountTooSmall ? CheckoutOutcome.TotalTooSmall : CheckoutOutcome.PaymentUnavailable, quote);
        }

        payment.ProviderPaymentId = started.ProviderPaymentId;
        payment.Status = started.State;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (exception.IsLostRace())
        {
            // The order was cancelled meanwhile, or can't be saved now, so this payment must not be paid.
            await gateway.CancelAsync(account, started.ProviderPaymentId, cancellationToken);
            throw;
        }

        return new(CheckoutOutcome.Placed, quote, new(order.Number, token, started));
    }

    /// <summary>The orders this one takes the place of: the ones it names, and one the same request left behind.</summary>
    private async Task<List<Order>> EarlierOrdersAsync(CheckoutRequest request, CancellationToken cancellationToken)
    {
        var replaced = request.Replaces is null ? null : AccountTokens.Hash(request.Replaces);
        return await db.Orders.AsTracking().Include(order => order.Payments)
            .Where(order => order.CheckoutKey == request.Key
                || (request.ReplacesAttempt != null && order.CheckoutKey == request.ReplacesAttempt)
                || (replaced != null && order.TrackingTokenHash == replaced))
            .Where(order => order.Status != OrderStatus.Cancelled && order.Status != OrderStatus.Expired)
            .ToListAsync(cancellationToken);
    }

    private async Task<bool> IsFullAsync(Guid tenantId, DateTime utc, CancellationToken cancellationToken)
    {
        var since = utc.AddDays(-1);
        return await db.Tenants.AnyAsync(tenant => tenant.Id == tenantId && tenant.VisitorId != null, cancellationToken)
            && await db.Orders.CountAsync(order => order.PlacedAtUtc > since, cancellationToken) >= VisitorOrdersPerDay;
    }

    private async Task<bool> HasRoomAsync(
        Store store, StoreTerms terms, Cart cart, DateTime utc, IReadOnlyCollection<Guid> ignoring, CancellationToken cancellationToken) =>
        cart.PickupAtUtc is not { } at || (await db.PickupTimesWithRoomAsync(store, terms.Ordering, utc, ignoring, cancellationToken)).Contains(at);

    /// <summary>The customer with this email. When there is none, nobody else can add one until the transaction ends.</summary>
    private async Task<Guid?> FindCustomerAsync(Guid tenantId, CheckoutContact contact, CancellationToken cancellationToken)
    {
        var hash = Customer.HashOf(contact.Email);
        var known = db.Customers.Where(customer => customer.EmailHash == hash).Select(customer => (Guid?)customer.Id);
        if (await known.SingleOrDefaultAsync(cancellationToken) is { } id)
        {
            await db.LockUntilCommitAsync(CustomerErasing.LockName(id), cancellationToken);
            // They may have been erased while this waited; then this order makes them a new customer.
            if (await known.SingleOrDefaultAsync(cancellationToken) is { } still)
            {
                return still;
            }
        }

        await db.LockUntilCommitAsync($"customers:{tenantId}", cancellationToken);
        return await known.SingleOrDefaultAsync(cancellationToken);
    }

    /// <summary>A customer with no orders yet. Anyone can type an email, so an order counts once a payment shows it is real.</summary>
    private Guid AddCustomer(CheckoutContact contact, DateTime utc) => db.Customers.Add(new()
    {
        Name = contact.Name,
        Email = contact.Email,
        EmailHash = Customer.HashOf(contact.Email),
        Phone = contact.Phone,
        FirstOrderAtUtc = utc,
        LastOrderAtUtc = utc,
        OrderCount = 0,
    }).Entity.Id;

    /// <summary>Whether the same request, sent again after its key was let go, saved its order first.</summary>
    private static bool IsSameRequest(Exception exception) =>
        exception is DbUpdateException { InnerException: SqlException { Number: 2601 } sql } && sql.Message.Contains(nameof(Order.CheckoutKey), StringComparison.Ordinal);

    [LoggerMessage(LogLevel.Error, "The payment provider couldn't be used at checkout ({Reason}): {Detail}")]
    private static partial void LogPaymentFailed(ILogger logger, PaymentFailure reason, string detail);
}
