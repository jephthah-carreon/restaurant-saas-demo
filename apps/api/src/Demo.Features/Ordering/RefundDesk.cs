using Demo.Data;
using Demo.Data.Payments;
using Demo.Platform.Audit;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Microsoft.EntityFrameworkCore;

namespace Demo.Features.Ordering;

/// <summary>What a refund is of (D10.4 (1)).</summary>
public enum RefundKind
{
    /// <summary>All that wasn't given back yet, the tip too.</summary>
    Full,

    /// <summary>Some of the lines.</summary>
    Lines,

    /// <summary>An amount, such as for a long wait.</summary>
    Amount,
}

/// <summary>A refund as staff ask for it.</summary>
/// <param name="Kind">What it is of.</param>
/// <param name="Quantities">How many of each line, where a combo takes its parts with it; for <see cref="RefundKind.Lines"/>.</param>
/// <param name="AmountMinor">How much, tax included; for <see cref="RefundKind.Amount"/>.</param>
/// <param name="TipMinor">How much of the tip; a full refund gives all of it.</param>
/// <param name="Reason">Why.</param>
/// <param name="Note">More about it.</param>
/// <param name="Cancel">Whether the order is cancelled with it, which a full refund of an order nobody has started on can do.</param>
public sealed record StaffRefund(
    RefundKind Kind, IReadOnlyDictionary<Guid, int> Quantities, long AmountMinor, long TipMinor, RefundReason Reason, string? Note, bool Cancel);

/// <summary>What became of a refund.</summary>
public enum StaffRefundOutcome
{
    /// <summary>It is recorded. The refund itself says whether the provider has done it.</summary>
    Made,

    /// <summary>Nobody paid for the order, or all of it was given back.</summary>
    NothingToGiveBack,

    /// <summary>The order is past the point where it can be cancelled.</summary>
    AlreadyStarted,

    /// <summary>A provider that isn't in use now took the payment.</summary>
    OtherProvider,

    ChangedMeanwhile,
    LinesNotPossible,
    AmountNotPossible,
    TipNotPossible,
    NotFound,
}

/// <summary>What became of a refund, or would become of one.</summary>
/// <param name="Outcome">What became of it.</param>
/// <param name="Left">What could be given back, when it asked too much.</param>
/// <param name="Plan">What it gives back; empty when it only cancels an order whose money went back before.</param>
public sealed record StaffRefundResult(StaffRefundOutcome Outcome, RefundLeft? Left = null, RefundPlan? Plan = null);

/// <summary>Gives money back for an order that was paid (D10.4).</summary>
public sealed class RefundDesk(
    DemoDbContext db, IPaymentGateway gateway, RefundSettling settling, AuditContextHolder audit, IAuditWriter intents, TimeProvider time)
{
    /// <summary>What a refund would give back. Writes nothing.</summary>
    /// <param name="storeId">The store whose order it must be.</param>
    /// <param name="orderId">The order.</param>
    /// <param name="version">The row version the staff member looked at.</param>
    /// <param name="asked">What to give back.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<StaffRefundResult> PreviewAsync(
        Guid storeId, Guid orderId, ReadOnlyMemory<byte> version, StaffRefund asked, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(asked);
        return (await PrepareAsync(await LoadAsync(storeId, orderId, cancellationToken), version, asked, cancellationToken)).Result;
    }

    /// <summary>Records the refund with its amount held, and sends it to the provider.</summary>
    /// <param name="storeId">The store whose order it must be.</param>
    /// <param name="orderId">The order.</param>
    /// <param name="version">The row version the staff member looked at, so nobody gives back what someone else just did.</param>
    /// <param name="asked">What to give back.</param>
    /// <param name="stopping">The host's stopping token: once saved, the refund is sent whether or not the browser waits.</param>
    public async Task<StaffRefundResult> RefundAsync(
        Guid storeId, Guid orderId, ReadOnlyMemory<byte> version, StaffRefund asked, CancellationToken stopping)
    {
        ArgumentNullException.ThrowIfNull(asked);
        var actor = audit.Current ?? throw new InvalidOperationException("A refund needs someone who gives it.");
        var order = await LoadAsync(storeId, orderId, stopping);
        var (result, payment) = await PrepareAsync(order, version, asked, stopping);
        if (order is null || result is not { Outcome: StaffRefundOutcome.Made, Plan: { } plan })
        {
            return result;
        }

        var now = time.GetUtcNow().UtcDateTime;
        if (payment is null)
        {
            order.CancelPaid(now, actor.ActorType, actor.ActorId);
            intents.Record(new("order.cancelled", nameof(Order), order.Id.ToString("D"), asked.Reason.ToString(), new { order.Number }));
            return await IsSavedAsync() ? result : new(StaffRefundOutcome.ChangedMeanwhile);
        }

        var store = await db.Stores.IncludeArchived().SingleAsync(row => row.Id == storeId, stopping);
        var day = store.TradingDayAt(now);
        var refund = new Refund
        {
            PaymentId = payment.Id,
            AmountMinor = plan.AmountMinor,
            TipMinor = plan.TipMinor,
            TaxMinor = plan.TaxMinor,
            Reason = asked.Reason,
            // Erasing went over the order already, so nothing would empty a note written now.
            Note = order.DetailsErasedAtUtc is null ? asked.Note : null,
            BusinessDate = day.BusinessDate,
            LocalHour = day.LocalHour,
            Lines = [.. plan.Lines],
        };
        order.GiveBack(refund);
        if (asked.Cancel)
        {
            order.CancelPaid(now, actor.ActorType, actor.ActorId);
        }

        // The note stays on the refund only, where it can be erased with the customer's details.
        intents.Record(new(
            "order.refunded",
            nameof(Order),
            order.Id.ToString("D"),
            asked.Reason.ToString(),
            new
            {
                order.Number,
                Kind = asked.Kind.ToString(),
                refund.AmountMinor,
                refund.TipMinor,
                refund.TaxMinor,
                order.RefundedMinor,
                order.TotalMinor,
                order.Currency,
                Cancelled = asked.Cancel,
            }));
        if (!await IsSavedAsync())
        {
            return new(StaffRefundOutcome.ChangedMeanwhile);
        }

        await settling.SendAsync(gateway, refund.Id, mayRepeat: true, stopping);
        return result;

        async Task<bool> IsSavedAsync()
        {
            try
            {
                await db.SaveChangesAsync(CancellationToken.None);
                return true;
            }
            catch (Exception exception) when (exception.IsLostRace())
            {
                return false;
            }
        }
    }

    private Task<Order?> LoadAsync(Guid storeId, Guid orderId, CancellationToken cancellationToken) => db.Orders.AsTracking()
        .Include(row => row.Lines).ThenInclude(line => line.Taxes).ThenInclude(share => share.OrderTax)
        .Include(row => row.Payments)
        .Include(row => row.Refunds).ThenInclude(row => row.Lines).ThenInclude(line => line.Taxes)
        .AsSplitQuery()
        .SingleOrDefaultAsync(row => row.Id == orderId && row.StoreId == storeId, cancellationToken);

    private async Task<(StaffRefundResult Result, Payment? Payment)> PrepareAsync(
        Order? order, ReadOnlyMemory<byte> version, StaffRefund asked, CancellationToken cancellationToken)
    {
        var prepared = Prepare(order, version, asked);
        if (order is null || prepared.Result.Outcome is StaffRefundOutcome.Made or StaffRefundOutcome.ChangedMeanwhile)
        {
            return prepared;
        }

        // The order is read before its refunds, so one made in between looks like too much was asked. Saving checks the version itself.
        return await db.Orders.AnyAsync(row => row.Id == order.Id && row.RowVersion == order.RowVersion, cancellationToken)
            ? prepared
            : (new(StaffRefundOutcome.ChangedMeanwhile), null);
    }

    /// <summary>What to do for what was asked, and the payment it goes back to: none when all of the money went back before.</summary>
    private (StaffRefundResult Result, Payment? Payment) Prepare(Order? order, ReadOnlyMemory<byte> version, StaffRefund asked)
    {
        if (order is null)
        {
            return (new(StaffRefundOutcome.NotFound), null);
        }

        if (!version.Span.SequenceEqual(order.RowVersion))
        {
            return (new(StaffRefundOutcome.ChangedMeanwhile), null);
        }

        if (asked.Cancel && order.Status == OrderStatus.Paid && order.RefundedMinor == order.TotalMinor)
        {
            return (new(StaffRefundOutcome.Made, Plan: new([], 0)), null);
        }

        if (order.PaymentStatus == PaymentStatus.Unpaid || order.RefundedMinor == order.TotalMinor
            || order.Payments.Find(row => row.Status == PaymentState.Succeeded) is not { } payment)
        {
            return (new(StaffRefundOutcome.NothingToGiveBack), null);
        }

        if (asked.Cancel && order.Status != OrderStatus.Paid)
        {
            return (new(StaffRefundOutcome.AlreadyStarted), null);
        }

        if (payment.Provider != gateway.Provider)
        {
            return (new(StaffRefundOutcome.OtherProvider), null);
        }

        var left = OrderRefunding.LeftOf(order);
        var quantities = OrderRefunding.WithParts(order, asked.Quantities);
        if (Impossible(asked, quantities, left) is { } impossible)
        {
            return (new(impossible, left), null);
        }

        var plan = asked.Kind switch
        {
            RefundKind.Full => OrderRefunding.Everything(order),
            RefundKind.Amount when asked.AmountMinor > 0 => OrderRefunding.OfAmount(order, asked.AmountMinor, asked.TipMinor),
            _ => OrderRefunding.OfLines(order, quantities, asked.TipMinor),
        };
        return plan.AmountMinor == 0
            ? (new(asked.Kind == RefundKind.Lines ? StaffRefundOutcome.LinesNotPossible : StaffRefundOutcome.AmountNotPossible, left), null)
            : (new(StaffRefundOutcome.Made, left, plan), payment);
    }

    private static StaffRefundOutcome? Impossible(StaffRefund asked, IReadOnlyDictionary<Guid, int> quantities, RefundLeft left)
    {
        if (asked.Kind == RefundKind.Full)
        {
            return null;
        }

        if (asked.TipMinor < 0 || asked.TipMinor > left.TipMinor)
        {
            return StaffRefundOutcome.TipNotPossible;
        }

        if (asked.Kind == RefundKind.Amount)
        {
            return asked.AmountMinor < 0 || asked.AmountMinor > left.AmountMinor ? StaffRefundOutcome.AmountNotPossible : null;
        }

        return asked.Quantities.Any(line => line.Value < 1 || TooMany(line)) || quantities.Any(TooMany) ? StaffRefundOutcome.LinesNotPossible : null;

        bool TooMany(KeyValuePair<Guid, int> line) => line.Value > left.QuantityOf(line.Key);
    }
}
