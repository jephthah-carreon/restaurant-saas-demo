using System.Globalization;
using System.Text;
using Demo.Platform.Email;
using Demo.Platform.Monetary;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Demo.Data.Payments;

/// <summary>
/// Sends refunds to the payment provider and records what becomes of them (D10.4 (4)). The API sends one as soon as it is
/// saved, the worker sends those that got no answer, and the provider's messages settle the slow ones.
/// </summary>
public sealed partial class RefundSettling(
    DemoDbContext db, IEmailOutbox outbox, IOptions<OrderEmailOptions> emails, TimeProvider time, ILogger<RefundSettling> logger)
{
    /// <summary>How often it looks again when something else about the order changes at the same moment.</summary>
    private const int Attempts = 5;

    /// <summary>Sends a saved refund that the provider hasn't confirmed. Without an answer it stays pending, and its amount stays held.</summary>
    /// <param name="gateway">Who takes the payments now.</param>
    /// <param name="refundId">The refund.</param>
    /// <param name="mayRepeat">Whether the provider still remembers an earlier try, so asking again can't give the money back twice.</param>
    /// <param name="stopping">The host's stopping token: a refund that has begun must finish.</param>
    /// <returns>Whether the provider has it, or refused it.</returns>
    public async Task<bool> SendAsync(IPaymentGateway gateway, Guid refundId, bool mayRepeat, CancellationToken stopping)
    {
        ArgumentNullException.ThrowIfNull(gateway);
        var due = await db.Orders
            .SelectMany(order => order.Refunds.Where(refund => refund.Id == refundId), (order, refund) => new
            {
                order.Id,
                order.TenantId,
                order.Currency,
                refund.AmountMinor,
                refund.Status,
                refund.ProviderRefundId,
                refund.PaymentId,
            })
            .SingleAsync(stopping);
        if (due is not { Status: RefundStatus.Pending, ProviderRefundId: null })
        {
            return true;
        }

        var payment = await db.Set<Payment>().SingleAsync(row => row.Id == due.PaymentId, stopping);
        if (payment.Provider != gateway.Provider)
        {
            LogOtherProvider(logger, refundId, due.Id, payment.Provider);
            return false;
        }

        // Kept before it is asked: from then on the money may be gone, whatever is heard.
        var isFirst = false;
        await ChangeAsync(
            refundId,
            sent =>
            {
                isFirst = sent.SentAtUtc is null;
                sent.SentAtUtc ??= time.GetUtcNow().UtcDateTime;
            },
            stopping);

        (string? Id, RefundStatus Status) answer;
        var account = await db.PaymentAccountOfAsync(due.TenantId, stopping);
        ProviderRefund? made = null;
        if (!isFirst)
        {
            // A provider can repeat its first answer to the same try, even "I'm broken", so what it has is looked up first.
            try
            {
                made = await gateway.FindRefundAsync(account, payment.ProviderPaymentId!, refundId, stopping);
            }
            catch (PaymentProviderException exception) when (exception.Reason == PaymentFailure.NotSetUp)
            {
                LogNotSetUp(logger, refundId, due.Id, exception.Message);
                return false;
            }
            catch (PaymentProviderException exception)
            {
                LogNoAnswer(logger, refundId, due.Id, exception.Message);
                return false;
            }

            if (made is null && !mayRepeat)
            {
                return false;
            }
        }

        try
        {
            made ??= await gateway.RefundAsync(
                account,
                new(refundId, due.Id, due.TenantId, payment.ProviderPaymentId!, Money.FromMinor(due.AmountMinor, due.Currency)),
                stopping);
            answer = (made.ProviderRefundId, made.Status);
        }
        catch (PaymentProviderException exception) when (exception.Reason == PaymentFailure.Unknown)
        {
            LogNoAnswer(logger, refundId, due.Id, exception.Message);
            return false;
        }
        catch (PaymentProviderException exception) when (exception.Reason == PaymentFailure.NotSetUp)
        {
            // Our own keys or settings are wrong, which says nothing about an earlier try.
            LogNotSetUp(logger, refundId, due.Id, exception.Message);
            if (isFirst)
            {
                await ChangeAsync(refundId, sent => sent.SentAtUtc = null, CancellationToken.None);
            }

            return false;
        }
        catch (PaymentProviderException exception)
        {
            LogRefused(logger, refundId, due.Id, exception.Reason, exception.Message);
            answer = (null, RefundStatus.Failed);
        }

        for (var attempt = 1; ; attempt++)
        {
            db.ChangeTracker.Clear();
            var order = await db.Orders.AsTracking().Include(row => row.Refunds).SingleAsync(row => row.Id == due.Id, CancellationToken.None);
            var refund = order.Refunds.Single(row => row.Id == refundId);
            if (answer.Id is null && refund is not { Status: RefundStatus.Pending, ProviderRefundId: null })
            {
                // The provider's own message about it came first, and knows better than a refusal.
                return true;
            }

            await ApplyAsync(order, refund, answer.Id, answer.Status, CancellationToken.None);
            try
            {
                // The provider has done it, so this is recorded even while the host stops.
                await db.SaveChangesAsync(CancellationToken.None);
                return true;
            }
            catch (Exception exception) when (attempt < Attempts && exception.IsLostRace())
            {
                // Something changed the order since it was read, perhaps the provider's own message about this refund.
            }
        }
    }

    /// <summary>Changes a refund, again from a fresh read when something else did at the same moment, such as erasing the customer.</summary>
    private async Task ChangeAsync(Guid refundId, Action<Refund> change, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            change(await db.Set<Refund>().AsTracking().SingleAsync(row => row.Id == refundId, cancellationToken));
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return;
            }
            catch (Exception exception) when (attempt < Attempts && exception.IsLostRace())
            {
                db.ChangeTracker.Clear();
            }
        }
    }

    /// <summary>Brings a refund and its order up to date, with the customer's email once it is through; saved with the caller's next save.</summary>
    /// <remarks>The order must be tracked, with all its refunds.</remarks>
    public async Task ApplyAsync(Order order, Refund refund, string? providerRefundId, RefundStatus status, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(refund);
        var isNew = refund.ProviderRefundId is null && providerRefundId is not null;
        refund.ProviderRefundId ??= providerRefundId;
        var isSettled = order.Settle(refund, status);
        if (isSettled && status == RefundStatus.Failed)
        {
            refund.FailedAtUtc = time.GetUtcNow().UtcDateTime;
        }

        if (isNew || isSettled)
        {
            // The order shows its refunds, so it gets a new version with them.
            db.Entry(order).Property(row => row.UpdatedAtUtc).IsModified = true;
        }

        if (isSettled && status == RefundStatus.Succeeded)
        {
            await WriteAsync(order, refund, cancellationToken);
        }
        else if (isSettled)
        {
            LogFailed(logger, refund.Id, order.Id);
        }
    }

    /// <summary>The credit receipt: what goes back, with each tax reversed (D10.5 (6)). It has no link, since the tokens of earlier ones can't be read back.</summary>
    private async Task WriteAsync(Order order, Refund refund, CancellationToken cancellationToken)
    {
        if (order.CustomerEmail is not { } email || EmailSenders.PlainAddress(email) is null)
        {
            return;
        }

        var store = await db.Stores.IncludeArchived().Where(row => row.Id == order.StoreId).Select(row => row.Name).SingleAsync(cancellationToken);
        var tenant = await db.Tenants.Where(row => row.Id == order.TenantId).Select(row => new { row.Name, IsDemo = row.IsSeeded || row.VisitorId != null }).SingleAsync(cancellationToken);
        var card = await db.Set<Payment>().Where(row => row.Id == refund.PaymentId).Select(row => new { row.CardBrand, row.CardLast4 }).SingleAsync(cancellationToken);
        var body = new StringBuilder();
        if (refund.IsOfOrder)
        {
            var what = order.Status == OrderStatus.Cancelled ? "cancelled your order and gave your money back" : "gave you money back for your order";
            Line($"{tenant.Name} {what}.");
            Line($"");
            Line($"Credit receipt");
            Line($"Order {order.Number} at {store}, {order.BusinessDate:yyyy-MM-dd}");
            if (order.TaxId is not null)
            {
                Line($"{order.TaxIdLabel} {order.TaxId}");
            }

            await WriteLinesAsync(order, refund, Line, cancellationToken);
        }
        else
        {
            Line($"Your payment for order {order.Number} at {store} came when the order no longer needed it, so all of it goes back.");
        }

        Line($"Total given back: {Amount(refund.AmountMinor, order)} {order.Currency}");
        Line($"");
        var way = card.CardLast4 is null ? "the way you paid" : $"your {card.CardBrand} card ending in {card.CardLast4}";
        Line($"It goes back to {way}.");
        Line($"Banks can take 5 to 10 days to show it.");
        outbox.Enqueue(new(email, $"Money back for order {order.Number}", body.ToString(), Demo: emails.Value.StayInApp || tenant.IsDemo), order.Id);

        void Line(FormattableString text) => body.Append(text.ToString(CultureInfo.InvariantCulture)).Append('\n');
    }

    private async Task WriteLinesAsync(Order order, Refund refund, Action<FormattableString> line, CancellationToken cancellationToken)
    {
        var parts = await db.Set<RefundLine>().Where(row => row.RefundId == refund.Id).Include(row => row.Taxes).ToListAsync(cancellationToken);
        var sold = await db.Set<OrderLine>().Where(row => row.OrderId == order.Id).ToDictionaryAsync(row => row.Id, cancellationToken);
        var taxes = await db.Set<OrderTax>().Where(row => row.OrderId == order.Id).OrderBy(row => row.SortOrder).ToListAsync(cancellationToken);
        var whole = parts.Where(part => part.Quantity > 0).OrderBy(part => sold[part.OrderLineId].SortOrder).ToList();
        foreach (var part in whole.Where(part => !IsUnderCombo(part)))
        {
            // A combo's money is on its parts.
            var under = whole.Where(row => sold[row.OrderLineId].ParentLineId == part.OrderLineId).ToList();
            if (PriceOf(part) + under.Sum(PriceOf) is > 0 and var price)
            {
                line($"{part.Quantity} x {sold[part.OrderLineId].Name}: {Amount(price, order)}");
                under.ForEach(row => line($"   {row.Quantity} x {sold[row.OrderLineId].Name}"));
            }
        }

        if (parts.Where(part => part.Quantity == 0).Sum(PriceOf) is > 0 and var shared)
        {
            line($"Off your order: {Amount(shared, order)}");
        }

        foreach (var tax in taxes)
        {
            if (parts.SelectMany(part => part.Taxes).Where(part => part.OrderTaxId == tax.Id).Sum(part => part.TaxMinor) is > 0 and var back)
            {
                line($"{(order.PricesIncludeTax ? "Includes " : "")}{tax.Name}: {Amount(back, order)}");
            }
        }

        if (refund.TipMinor > 0)
        {
            line($"Tip: {Amount(refund.TipMinor, order)}");
        }

        bool IsUnderCombo(RefundLine part) => whole.Exists(row => row.OrderLineId == sold[part.OrderLineId].ParentLineId);

        long PriceOf(RefundLine part) => part.AmountMinor - (order.PricesIncludeTax ? 0 : part.TaxMinor);
    }

    private static string Amount(long minor, Order order) =>
        string.Create(CultureInfo.InvariantCulture, $"-{Money.FromMinor(minor, order.Currency).Amount:0.00}");

    [LoggerMessage(LogLevel.Warning, "The provider didn't answer about refund {RefundId} of order {OrderId}, so it is sent again later: {Detail}")]
    private static partial void LogNoAnswer(ILogger logger, Guid refundId, Guid orderId, string detail);

    [LoggerMessage(LogLevel.Error, "Refund {RefundId} of order {OrderId} waits until the payment provider is set up right: {Detail}")]
    private static partial void LogNotSetUp(ILogger logger, Guid refundId, Guid orderId, string detail);

    [LoggerMessage(LogLevel.Error, "The provider refused refund {RefundId} of order {OrderId} ({Reason}): {Detail}")]
    private static partial void LogRefused(ILogger logger, Guid refundId, Guid orderId, PaymentFailure reason, string detail);

    [LoggerMessage(LogLevel.Error, "Refund {RefundId} of order {OrderId} waits for {Provider}, which isn't in use now")]
    private static partial void LogOtherProvider(ILogger logger, Guid refundId, Guid orderId, string provider);

    [LoggerMessage(LogLevel.Error, "Refund {RefundId} of order {OrderId} failed, so the restaurant still has the money")]
    private static partial void LogFailed(ILogger logger, Guid refundId, Guid orderId);
}
