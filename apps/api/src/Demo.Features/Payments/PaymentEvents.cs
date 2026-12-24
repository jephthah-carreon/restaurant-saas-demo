using Demo.Data;
using Demo.Data.Messaging;
using Demo.Data.Payments;
using Demo.Features.Ordering;
using Demo.Platform.Audit;
using Demo.Platform.Messaging;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Demo.Features.Payments;

/// <summary>Whose payment it is.</summary>
public sealed record PaymentOwner(Guid TenantId, Guid OrderId);

/// <summary>Brings a payment and its order up to date with what the provider says happened (D10.3 (4)).</summary>
public sealed partial class PaymentEvents(
    DemoDbContext db, IWebhookInbox inbox, OrderEmails emails, RefundSettling refunds, TimeProvider time, ILogger<PaymentEvents> logger)
{
    /// <summary>Which restaurant's payment it is, by our own row. Needs a login that reads across tenants.</summary>
    public static Task<PaymentOwner?> OwnerAsync(
        DemoDbContext acrossTenants, string provider, string providerPaymentId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(acrossTenants);
        return acrossTenants.Set<Payment>().IgnoreTenantFilter()
            .Where(payment => payment.Provider == provider && payment.ProviderPaymentId == providerPaymentId)
            .Select(payment => new PaymentOwner(payment.TenantId, payment.OrderId))
            .SingleOrDefaultAsync(cancellationToken);
    }

    /// <summary>Does what the event asks, once: nothing when it was handled before, here or at this very moment.</summary>
    /// <param name="source">Which webhook sent it, such as <c>stripe-us</c>.</param>
    /// <param name="provider">Who takes the payment.</param>
    /// <param name="happened">The event.</param>
    /// <param name="payload">The event as it arrived.</param>
    /// <param name="cancellationToken">Stops it, with nothing kept.</param>
    /// <exception cref="DbUpdateConcurrencyException">Something else changed the order meanwhile; try again in a new scope.</exception>
    public async Task HandleAsync(
        string source, string provider, PaymentEvent happened, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(happened);
        if (await inbox.SeenAsync(source, happened.Id, cancellationToken))
        {
            return;
        }

        var order = await db.Orders.AsTracking().Include(row => row.Payments).Include(row => row.Refunds).AsSplitQuery()
            .SingleAsync(
                row => row.Payments.Any(payment => payment.Provider == provider && payment.ProviderPaymentId == happened.ProviderPaymentId),
                cancellationToken);
        var payment = order.Payments.Single(row => row.ProviderPaymentId == happened.ProviderPaymentId);
        switch (happened)
        {
            case PaymentSucceeded success when payment.Status is not (PaymentState.Succeeded or PaymentState.Mismatched or PaymentState.Unused):
                await SucceedAsync(order, payment, success, cancellationToken);
                break;
            case PaymentProcessing when payment.Status == PaymentState.Pending:
                payment.Status = PaymentState.Processing;
                break;
            case PaymentDeclined when payment.Status == PaymentState.Processing:
                payment.Status = PaymentState.Pending;
                break;
            case PaymentMethodUsed used:
                (payment.Method, payment.CardBrand, payment.CardLast4) = (used.Method, used.CardBrand, used.CardLast4);
                break;
            case PaymentRefunded { RefundId: var id } refunded when order.Refunds.Find(row => row.Id == id) is { } refund:
                await refunds.ApplyAsync(order, refund, refunded.ProviderRefundId, refunded.Status, cancellationToken);
                break;
            case PaymentRefunded unknown:
                LogUnknownRefund(logger, unknown.ProviderRefundId, order.Id);
                break;
            default:
                break;
        }

        if (db.Entry(payment).State == EntityState.Modified)
        {
            // The order shows its payment, so it gets a new version with it.
            db.Entry(order).Property(row => row.UpdatedAtUtc).IsModified = true;
        }

        inbox.Record(source, happened.Id, payload.Span);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (WebhookInbox.IsDuplicate(exception))
        {
            // The same event, sent twice at once: the other one did the work.
        }
    }

    private async Task SucceedAsync(Order order, Payment payment, PaymentSucceeded success, CancellationToken cancellationToken)
    {
        payment.PaidAtUtc = success.AtUtc;
        if (success.ReceivedMinor != payment.AmountMinor || success.Currency != order.Currency)
        {
            payment.Status = PaymentState.Mismatched;
            LogMismatch(logger, order.Id, success.ReceivedMinor, success.Currency, payment.AmountMinor, order.Currency);
            return;
        }

        // Another amount means a staff discount replaced this payment: the order waits for its new one.
        if (order.Status != OrderStatus.AwaitingPayment || payment.AmountMinor != order.TotalMinor)
        {
            var store = await db.Stores.IncludeArchived().SingleAsync(row => row.Id == order.StoreId, cancellationToken);
            order.ReturnUnused(payment, store.TradingDayAt(time.GetUtcNow().UtcDateTime).BusinessDate);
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

    [LoggerMessage(LogLevel.Error, "The provider names refund {ProviderRefundId} as ours, and order {OrderId} has no such refund")]
    private static partial void LogUnknownRefund(ILogger logger, string providerRefundId, Guid orderId);
}
