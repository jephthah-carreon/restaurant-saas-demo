using Demo.Platform.Audit;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Demo.Data.Payments;

/// <summary>What a payment that came in does to its order, whoever says so: the provider's message, or the provider when asked.</summary>
public sealed partial class PaymentSettling(DemoDbContext db, OrderEmails emails, TimeProvider time, ILogger<PaymentSettling> logger)
{
    /// <summary>
    /// Marks the order paid, sets the payment aside when the amount is wrong, or sends its money back when the order no
    /// longer needs it. Saved with the caller's next save.
    /// </summary>
    /// <param name="order">The order, tracked, with its payments and refunds.</param>
    /// <param name="payment">One of its payments, not settled before.</param>
    /// <param name="receivedMinor">What came in.</param>
    /// <param name="currency">Its currency.</param>
    /// <param name="atUtc">When it came in, as far as known.</param>
    /// <param name="cancellationToken">Stops it, with nothing kept.</param>
    public async Task SucceedAsync(
        Order order, Payment payment, long receivedMinor, string currency, DateTime atUtc, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(payment);
        payment.PaidAtUtc = atUtc;
        if (receivedMinor != payment.AmountMinor || currency != order.Currency)
        {
            payment.Status = PaymentState.Mismatched;
            LogMismatch(logger, order.Id, receivedMinor, currency, payment.AmountMinor, order.Currency);
            return;
        }

        // Another amount means a staff discount replaced this payment: the order waits for its new one.
        if (order.Status != OrderStatus.AwaitingPayment || payment.AmountMinor != order.TotalMinor)
        {
            var store = await db.Stores.IncludeArchived().SingleAsync(row => row.Id == order.StoreId, cancellationToken);
            order.ReturnUnused(payment, store.TradingDayAt(time.GetUtcNow().UtcDateTime));
            LogUnused(logger, payment.Id, order.Id, order.Status);
            return;
        }

        payment.Status = PaymentState.Succeeded;

        // Our own clock, like every step of the order: the provider's has whole seconds and could stand before the order.
        order.MarkPaid(time.GetUtcNow().UtcDateTime, ActorType.System);
        if (order.CustomerId is { } customerId)
        {
            var customer = await db.Customers.AsTracking().SingleAsync(row => row.Id == customerId, cancellationToken);
            customer.Ordered(order);
        }

        await emails.ConfirmAsync(order, cancellationToken);
    }

    [LoggerMessage(LogLevel.Error, "Order {OrderId} was paid {Received} {ReceivedCurrency} where {Expected} {Currency} was asked, so it isn't going to the kitchen")]
    private static partial void LogMismatch(ILogger logger, Guid orderId, long received, string receivedCurrency, long expected, string currency);

    [LoggerMessage(LogLevel.Warning, "Payment {PaymentId} came when order {OrderId} was {Status} and no longer needed it, so its money goes back")]
    private static partial void LogUnused(ILogger logger, Guid paymentId, Guid orderId, OrderStatus status);
}
