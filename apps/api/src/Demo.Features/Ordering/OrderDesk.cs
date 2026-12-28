using Demo.Data;
using Demo.Data.Payments;
using Demo.Platform.Audit;
using Demo.Platform.Monetary;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Demo.Features.Ordering;

/// <summary>How a change of an order's status ended.</summary>
public enum OrderMoveOutcome
{
    Moved,

    /// <summary>It had that status already, so nothing changed.</summary>
    AlreadyThere,

    /// <summary>Someone moved it first: it no longer has the status the change was meant for.</summary>
    MovedMeanwhile,

    /// <summary>That status can't follow the one it has.</summary>
    NotAllowed,

    /// <summary>It can't be cancelled as unpaid: its payment is through or on its way.</summary>
    PaymentStarted,

    PaymentUnavailable,
    NotFound,
}

/// <summary>Something off an order that isn't paid yet (D1.10).</summary>
/// <param name="Percent">The percent off what the items come to now; <see langword="null"/> for an amount.</param>
/// <param name="Amount">The amount off, in the order's currency; <see langword="null"/> for a percent.</param>
/// <param name="Reason">Why, for the audit log.</param>
public sealed record StaffDiscount(int? Percent, Money? Amount, string Reason);

/// <summary>How giving a discount ended.</summary>
public enum StaffDiscountOutcome
{
    Given,

    /// <summary>The order isn't the version it was meant for.</summary>
    ChangedMeanwhile,

    /// <summary>It no longer waits for its payment.</summary>
    NotUnpaid,

    /// <summary>The customer has paid, or is paying right now.</summary>
    PaymentStarted,

    /// <summary>It is more than the items come to, or comes to nothing.</summary>
    AmountNotPossible,

    /// <summary>It leaves nothing, or too little, to pay by card.</summary>
    TotalTooSmall,

    PaymentUnavailable,
    NotFound,
}

/// <summary>What a store's staff do with an order: move it along, or make it cheaper (D5.2, D9.4 (5), D1.10).</summary>
public sealed partial class OrderDesk(
    DemoDbContext db, IPaymentGateway gateway, AuditContextHolder audit, IAuditWriter intents, TimeProvider time, ILogger<OrderDesk> logger)
{
    /// <summary>How often it looks again when something else about the order changes at the same moment.</summary>
    private const int Attempts = 5;

    /// <param name="storeId">The store whose order it must be.</param>
    /// <param name="orderId">The order.</param>
    /// <param name="to">The status to give it.</param>
    /// <param name="expected">The status it had when the staff member looked.</param>
    /// <param name="stopping">The host's stopping token: a payment cancelled at the provider must be cancelled here too.</param>
    public async Task<OrderMoveOutcome> MoveAsync(Guid storeId, Guid orderId, OrderStatus to, OrderStatus expected, CancellationToken stopping)
    {
        var actor = audit.Current ?? throw new InvalidOperationException("An order needs an actor to move it.");
        for (var attempt = 1; ; attempt++)
        {
            db.ChangeTracker.Clear();
            var order = await db.Orders.AsTracking().Include(row => row.Payments).Include(row => row.DeliveryJobs).AsSplitQuery()
                .SingleOrDefaultAsync(row => row.Id == orderId && row.StoreId == storeId, stopping);
            if (order is null)
            {
                return OrderMoveOutcome.NotFound;
            }

            if (order.Status == to)
            {
                return OrderMoveOutcome.AlreadyThere;
            }

            if (order.Status != expected)
            {
                return OrderMoveOutcome.MovedMeanwhile;
            }

            if (!OrderSteps.After(order.Status, order.Type).Contains(to))
            {
                return OrderMoveOutcome.NotAllowed;
            }

            if (to == OrderStatus.Cancelled && await StopPaymentsAsync(order.TenantId, order.Id, order.Payments, stopping) is { } refused)
            {
                return refused;
            }

            order.MoveTo(to, time.GetUtcNow().UtcDateTime, actor.ActorType, actor.ActorId);
            try
            {
                await db.SaveChangesAsync(stopping);
                return OrderMoveOutcome.Moved;
            }
            catch (Exception exception) when (attempt < Attempts && exception.IsLostRace())
            {
                // Something changed it since it was read. What that was decides: look again.
            }
        }
    }

    /// <summary>
    /// Takes something off an unpaid order. A new payment takes the old one's place, which is stopped first, so no
    /// payment ever changes its amount while the customer pays it.
    /// </summary>
    /// <param name="storeId">The store whose order it must be.</param>
    /// <param name="orderId">The order.</param>
    /// <param name="version">The row version the staff member looked at.</param>
    /// <param name="discount">What to take off.</param>
    /// <param name="stopping">The host's stopping token: once the old payment is stopped, the order needs its new one.</param>
    public async Task<StaffDiscountOutcome> DiscountAsync(
        Guid storeId, Guid orderId, ReadOnlyMemory<byte> version, StaffDiscount discount, CancellationToken stopping)
    {
        ArgumentNullException.ThrowIfNull(discount);
        var actor = audit.Current ?? throw new InvalidOperationException("A discount needs someone who gives it.");
        long? discountedBefore = null;
        for (var attempt = 1; ; attempt++)
        {
            db.ChangeTracker.Clear();
            var order = await db.Orders.AsTracking()
                .Include(row => row.Lines).ThenInclude(line => line.Taxes)
                .Include(row => row.Taxes)
                .Include(row => row.Payments)
                .AsSplitQuery()
                .SingleOrDefaultAsync(row => row.Id == orderId && row.StoreId == storeId, stopping);
            if (order is null)
            {
                return StaffDiscountOutcome.NotFound;
            }

            if (order.Status != OrderStatus.AwaitingPayment)
            {
                return StaffDiscountOutcome.NotUnpaid;
            }

            // Looking again after something else changed, the order may have another version but not another price.
            if (discountedBefore is null ? !version.Span.SequenceEqual(order.RowVersion) : discountedBefore != order.DiscountMinor)
            {
                return StaffDiscountOutcome.ChangedMeanwhile;
            }

            discountedBefore = order.DiscountMinor;
            var items = OrderDiscounting.ItemsOf(order);
            var off = discount.Percent is { } percent ? Money.Round(items.Amount * percent / 100, order.Currency) : discount.Amount!;
            if (off.Minor < 1 || off.Minor > items.Minor)
            {
                return StaffDiscountOutcome.AmountNotPossible;
            }

            var before = order.TotalMinor;
            OrderDiscounting.TakeOff(order, off);
            if (!SmallestCharge.Allows(Money.FromMinor(order.TotalMinor, order.Currency)))
            {
                return StaffDiscountOutcome.TotalTooSmall;
            }

            var (payment, refused) = await ReplacePaymentsAsync(order, stopping);
            if (refused is { } reason)
            {
                return reason;
            }

            db.Set<OrderDiscount>().Add(new()
            {
                OrderId = order.Id,
                Kind = OrderDiscountKind.Comp,
                Reason = discount.Reason,
                AmountMinor = off.Minor,
                MembershipId = actor.ActorType == ActorType.StaffMember ? actor.ActorId : null,
                CreatedAtUtc = time.GetUtcNow().UtcDateTime,
            });
            intents.Record(new(
                "order.discounted",
                nameof(Order),
                order.Id.ToString("D"),
                discount.Reason,
                new { order.Number, discount.Percent, AmountMinor = off.Minor, TotalBeforeMinor = before, order.TotalMinor, order.Currency }));
            try
            {
                // The old payment is gone at the provider, so the order needs the new one even while the host stops.
                await db.SaveChangesAsync(CancellationToken.None);
                return StaffDiscountOutcome.Given;
            }
            catch (Exception exception) when (attempt < Attempts && exception.IsLostRace())
            {
                // Something changed it since it was read. What that was decides: look again.
                await DropAsync(order, payment!, stopping);
            }
        }
    }

    /// <summary>Gives the order a payment of its new total; the outcome when that can't be, with the order's old payment as it was.</summary>
    private async Task<(Payment? Payment, StaffDiscountOutcome? Refused)> ReplacePaymentsAsync(Order order, CancellationToken stopping)
    {
        var old = order.Payments.ToList();
        if (old.Exists(payment => payment.Status is PaymentState.Succeeded or PaymentState.Mismatched))
        {
            return (null, StaffDiscountOutcome.PaymentStarted);
        }

        // The provider's messages come in any order, so an older "processing" can stand after the decline that ended it.
        // Asked before anything is stopped: a bank's payment under way could be stopped too, and it must not be.
        foreach (var underWay in old.Where(payment => payment.Status == PaymentState.Processing))
        {
            try
            {
                var now = await gateway.FindAsync(await db.PaymentAccountOfAsync(order.TenantId, stopping), underWay.ProviderPaymentId!, stopping);
                if (now.State is not (PaymentState.Pending or PaymentState.Cancelled))
                {
                    return (null, StaffDiscountOutcome.PaymentStarted);
                }
            }
            catch (PaymentProviderException exception)
            {
                LogNotStarted(logger, order.Id, exception.Reason, exception.Message);
                return (null, StaffDiscountOutcome.PaymentUnavailable);
            }
        }

        var payment = db.Set<Payment>().Add(new() { OrderId = order.Id, Provider = gateway.Provider, AmountMinor = order.TotalMinor }).Entity;
        try
        {
            // Started before the old one is stopped, so a failure here changes nothing. Until it is saved nobody can pay it.
            var started = await gateway.StartAsync(
                await db.PaymentAccountOfAsync(order.TenantId, stopping),
                new(payment.Id, order.Id, order.TenantId, Money.FromMinor(order.TotalMinor, order.Currency)),
                stopping);
            (payment.ProviderPaymentId, payment.Status) = (started.ProviderPaymentId, started.State);
        }
        catch (PaymentProviderException exception)
        {
            LogNotStarted(logger, order.Id, exception.Reason, exception.Message);
            return (null, exception.Reason == PaymentFailure.AmountTooSmall ? StaffDiscountOutcome.TotalTooSmall : StaffDiscountOutcome.PaymentUnavailable);
        }

        if (await StopPaymentsAsync(order.TenantId, order.Id, old, stopping) is { } refused)
        {
            await DropAsync(order, payment, stopping);
            return (null, refused == OrderMoveOutcome.PaymentStarted ? StaffDiscountOutcome.PaymentStarted : StaffDiscountOutcome.PaymentUnavailable);
        }

        old.FindAll(replaced => replaced.Status != PaymentState.Unused).ForEach(replaced => replaced.Status = PaymentState.Cancelled);
        return (payment, null);
    }

    /// <summary>Cancels a payment that was started and never saved. Nobody can pay it, so it may also fail.</summary>
    private async Task DropAsync(Order order, Payment payment, CancellationToken stopping)
    {
        try
        {
            await gateway.CancelAsync(await db.PaymentAccountOfAsync(order.TenantId, stopping), payment.ProviderPaymentId!, stopping);
        }
        catch (PaymentProviderException exception)
        {
            LogNotStopped(logger, order.Id, exception.Reason, exception.Message);
        }
    }

    /// <summary>Stops payments of an order at the provider; the outcome when one can't be stopped.</summary>
    private async Task<OrderMoveOutcome?> StopPaymentsAsync(Guid tenantId, Guid orderId, List<Payment> payments, CancellationToken stopping)
    {
        if (payments.Exists(payment => payment.Status is PaymentState.Succeeded or PaymentState.Mismatched))
        {
            return OrderMoveOutcome.PaymentStarted;
        }

        var account = await db.PaymentAccountOfAsync(tenantId, stopping);
        try
        {
            return await gateway.StopAsync(account, payments, stopping) is null ? null : OrderMoveOutcome.PaymentStarted;
        }
        catch (PaymentProviderException exception)
        {
            LogNotStopped(logger, orderId, exception.Reason, exception.Message);
            return OrderMoveOutcome.PaymentUnavailable;
        }
    }

    [LoggerMessage(LogLevel.Error, "A new payment of order {OrderId} couldn't be started ({Reason}): {Detail}")]
    private static partial void LogNotStarted(ILogger logger, Guid orderId, PaymentFailure reason, string detail);

    [LoggerMessage(LogLevel.Error, "The payment of order {OrderId} couldn't be cancelled ({Reason}): {Detail}")]
    private static partial void LogNotStopped(ILogger logger, Guid orderId, PaymentFailure reason, string detail);
}
