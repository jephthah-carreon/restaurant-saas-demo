using Demo.Data;
using Demo.Features.Payments;
using Demo.Platform.Audit;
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

/// <summary>Moves an order along for a store's staff (D5.2, D9.4 (5)).</summary>
public sealed partial class OrderDesk(DemoDbContext db, IPaymentGateway gateway, AuditContextHolder audit, TimeProvider time, ILogger<OrderDesk> logger)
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

            if (to == OrderStatus.Cancelled && await StopPaymentsAsync(order, stopping) is { } refused)
            {
                return refused;
            }

            order.MoveTo(to, time.GetUtcNow().UtcDateTime, actor.ActorType, actor.ActorId);
            try
            {
                await db.SaveChangesAsync(stopping);
                return OrderMoveOutcome.Moved;
            }
            catch (DbUpdateConcurrencyException) when (attempt < Attempts)
            {
                // Something changed it since it was read. What that was decides: look again.
            }
        }
    }

    /// <summary>Stops an order's payments at the provider; the outcome when one can't be stopped.</summary>
    private async Task<OrderMoveOutcome?> StopPaymentsAsync(Order order, CancellationToken stopping)
    {
        if (order.Payments.Exists(payment => payment.Status is PaymentState.Succeeded or PaymentState.Mismatched))
        {
            return OrderMoveOutcome.PaymentStarted;
        }

        var account = await db.PaymentAccountOfAsync(order.TenantId, stopping);
        try
        {
            foreach (var payment in order.Payments)
            {
                if (payment.ProviderPaymentId is { } id && (await gateway.CancelAsync(account, id, stopping)).State != PaymentState.Cancelled)
                {
                    return OrderMoveOutcome.PaymentStarted;
                }
            }

            return null;
        }
        catch (PaymentProviderException exception)
        {
            LogNotStopped(logger, order.Id, exception.Reason, exception.Message);
            return OrderMoveOutcome.PaymentUnavailable;
        }
    }

    [LoggerMessage(LogLevel.Error, "The payment of order {OrderId} couldn't be cancelled ({Reason}): {Detail}")]
    private static partial void LogNotStopped(ILogger logger, Guid orderId, PaymentFailure reason, string detail);
}
