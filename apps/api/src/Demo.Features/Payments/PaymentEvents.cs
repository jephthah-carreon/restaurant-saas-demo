using Demo.Data;
using Demo.Data.Messaging;
using Demo.Data.Payments;
using Demo.Platform.Messaging;
using Demo.Platform.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Demo.Features.Payments;

/// <summary>Whose payment it is.</summary>
public sealed record PaymentOwner(Guid TenantId, Guid OrderId);

/// <summary>Brings a payment and its order up to date with what the provider says happened (D10.3 (4)).</summary>
public sealed partial class PaymentEvents(
    DemoDbContext db, IWebhookInbox inbox, PaymentSettling payments, RefundSettling refunds, ILogger<PaymentEvents> logger)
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
                await payments.SucceedAsync(order, payment, success.ReceivedMinor, success.Currency, success.AtUtc, cancellationToken);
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

    [LoggerMessage(LogLevel.Error, "The provider names refund {ProviderRefundId} as ours, and order {OrderId} has no such refund")]
    private static partial void LogUnknownRefund(ILogger logger, string providerRefundId, Guid orderId);
}
