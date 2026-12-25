using Demo.Platform.Access;
using Demo.Platform.Audit;
using Demo.Platform.Data;
using Demo.Platform.Payments;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Identity;

namespace Demo.Platform.Ordering;

/// <summary>
/// What a customer ordered from a store, as it was sold (D9.4): names, prices, choices and tax rates are copies, so later
/// changes to the menu or the taxes never reach it. Every amount is in minor units of <see cref="Currency"/>.
/// <para>
/// The customer's details stand in their own nullable columns, all marked as personal data. They can be emptied, with
/// <see cref="DetailsErasedAtUtc"/> set, and the order keeps its items, amounts and taxes (D9.5 (4)).
/// </para>
/// </summary>
public sealed class Order : IHasStandardColumns, ITenantOwned, IStoreOwned
{
    public const int MaxTableNumberLength = 20;

    public const int MaxInstructionsLength = 500;

    public const int MaxAddressLineLength = 200;

    public const int MaxCityLength = 100;

    public const int MaxRegionLength = 50;

    public const int MaxPostalCodeLength = 12;

    public const int MaxExternalIdLength = 200;

    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    public Guid StoreId { get; init; }

    /// <summary>
    /// The key of the checkout request that placed it, until it is cancelled: one request can't leave two orders, however
    /// often it is sent. <see langword="null"/> when it came from elsewhere.
    /// </summary>
    public Guid? CheckoutKey { get; set; }

    /// <summary>The number people call it by, counted from 1 for each store and trading day.</summary>
    public required int Number { get; init; }

    /// <summary>The trading day it counts towards. Never changes, whatever the store's closeout hour becomes (D12.1).</summary>
    public required DateOnly BusinessDate { get; init; }

    /// <summary>The hour on the store's clock when it was placed.</summary>
    public required int LocalHour { get; init; }

    public required DateTime PlacedAtUtc { get; init; }

    public required OrderSource Source { get; init; }

    public required OrderType Type { get; init; }

    /// <summary>The outside system it came from; <see langword="null"/> for the platform's own orders (D25.2).</summary>
    public string? ExternalSource { get; init; }

    /// <summary>Its id in <see cref="ExternalSource"/>.</summary>
    public string? ExternalId { get; init; }

    public required Guid MenuId { get; init; }

    public Guid? CustomerId { get; set; }

    [PersonalData]
    public string? CustomerName { get; set; }

    [PersonalData]
    public string? CustomerEmail { get; set; }

    [PersonalData]
    public string? CustomerPhone { get; set; }

    /// <summary>The table to bring it to; dine-in only.</summary>
    public string? TableNumber { get; set; }

    /// <summary>When the customer wants to pick it up; <see langword="null"/> for as soon as possible.</summary>
    public DateTime? PickupAtUtc { get; set; }

    [PersonalData]
    public string? AddressLine1 { get; set; }

    [PersonalData]
    public string? AddressLine2 { get; set; }

    [PersonalData]
    public string? AddressCity { get; set; }

    /// <summary>The state.</summary>
    [PersonalData]
    public string? AddressRegion { get; set; }

    [PersonalData]
    public string? AddressPostalCode { get; set; }

    /// <summary>Reserved for delivery partners, like <see cref="AddressLongitude"/>; nothing fills it (D25.3).</summary>
    [PersonalData]
    public decimal? AddressLatitude { get; set; }

    [PersonalData]
    public decimal? AddressLongitude { get; set; }

    /// <summary>What the customer wants the store or the driver to know.</summary>
    [PersonalData]
    public string? Instructions { get; set; }

    /// <summary>When the customer's details were emptied, here and in everything that belongs to the order.</summary>
    public DateTime? DetailsErasedAtUtc { get; set; }

    /// <summary>The ISO 4217 code of every amount on the order.</summary>
    public required string Currency { get; init; }

    /// <summary>Whether the tax is inside the amounts, not on top of them.</summary>
    public required bool PricesIncludeTax { get; init; }

    /// <summary>What the store called its receipts when it was sold, such as Tax invoice; <see langword="null"/> when it had no tax settings.</summary>
    public string? ReceiptTitle { get; init; }

    /// <summary>What the store's tax number is called; <see langword="null"/> when its receipts show none.</summary>
    public string? TaxIdLabel { get; init; }

    /// <summary>The store's tax number when it was sold.</summary>
    public string? TaxId { get; init; }

    /// <summary>What was sold, before charges, discounts, tax and tip.</summary>
    public required long SubtotalMinor { get; init; }

    /// <summary>What the store charges besides the food, such as delivery.</summary>
    public required long ChargesMinor { get; set; }

    public long DiscountMinor { get; set; }

    public required long TaxMinor { get; set; }

    /// <summary>The tip, never taxed.</summary>
    public required long TipMinor { get; init; }

    /// <summary>What the customer pays.</summary>
    public required long TotalMinor { get; set; }

    /// <summary>What was given back or is on its way back; never more than <see cref="TotalMinor"/>.</summary>
    public long RefundedMinor { get; private set; }

    /// <summary>What a courier charged the store; <see langword="null"/> when it isn't known.</summary>
    public long? DeliveryCostMinor { get; set; }

    /// <summary>What an outside channel kept for itself.</summary>
    public long? ChannelCommissionMinor { get; init; }

    public OrderStatus Status { get; private set; } = OrderStatus.AwaitingPayment;

    public PaymentStatus PaymentStatus { get; private set; } = PaymentStatus.Unpaid;

    /// <summary>The staff member who entered it; <see langword="null"/> when the customer did.</summary>
    public Guid? CreatedByMembershipId { get; set; }

    /// <summary>The POS terminal or kiosk it was entered on.</summary>
    public Guid? DeviceId { get; set; }

    /// <summary>The demo visit that placed it, which shows visitors only their own emails (D7.4).</summary>
    public Guid? DemoSessionId { get; set; }

    /// <summary>The SHA-256 of the token in the customer's tracking link, which is never kept itself. Audited as set, without its value.</summary>
    [PersonalData]
    public byte[]? TrackingTokenHash { get; set; }

    /// <summary>
    /// The SHA-256 of the token in the link of the confirmation email. It has its own, since the browser's can't be read
    /// back when the email is written.
    /// </summary>
    [PersonalData]
    public byte[]? EmailTokenHash { get; set; }

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public List<OrderLine> Lines { get; } = [];

    /// <summary>An amount of a line as the customer sees it: a combo's own amount holds none of its parts', so they are added.</summary>
    public long WholeOf(OrderLine line, Func<OrderLine, long> amount)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(amount);
        return amount(line) + Lines.Where(part => part.ParentLineId == line.Id).Sum(amount);
    }

    /// <summary>Each tax on the whole order, as it is filed.</summary>
    public List<OrderTax> Taxes { get; } = [];

    public List<OrderDiscount> Discounts { get; } = [];

    public List<OrderStatusChange> History { get; } = [];

    public List<Payment> Payments { get; } = [];

    public List<Refund> Refunds { get; } = [];

    public List<DeliveryJob> DeliveryJobs { get; } = [];

    /// <summary>The whole total was paid, so the kitchen can have it.</summary>
    public void MarkPaid(DateTime utc, ActorType actor)
    {
        if (Status != OrderStatus.AwaitingPayment)
        {
            throw new InvalidOperationException($"Only an order awaiting payment can be paid; this one is {Status}.");
        }

        Step(OrderStatus.Paid, utc, actor);
        PaymentStatus = PaymentStatus.Paid;
    }

    /// <summary>Cancels an order nobody has paid for, with the payments started for it; what it held is free again.</summary>
    /// <remarks>Its <see cref="Payments"/> must be loaded, and cancelled at the provider first.</remarks>
    public void CancelUnpaid(DateTime utc, ActorType actor, Guid? actorId = null) => EndUnpaid(OrderStatus.Cancelled, utc, actor, actorId);

    /// <summary>Ends an order whose time to pay ran out, as <see cref="CancelUnpaid"/> does.</summary>
    /// <remarks>It asks the same.</remarks>
    public void ExpireUnpaid(DateTime utc) => EndUnpaid(OrderStatus.Expired, utc, ActorType.System, null);

    private void EndUnpaid(OrderStatus to, DateTime utc, ActorType actor, Guid? actorId)
    {
        if (Status != OrderStatus.AwaitingPayment)
        {
            throw new InvalidOperationException($"Only an order awaiting payment can end unpaid; this one is {Status}.");
        }

        Step(to, utc, actor, actorId);
        CheckoutKey = null;
        foreach (var payment in Payments.Where(payment => payment.Status != PaymentState.Unused))
        {
            payment.Status = PaymentState.Cancelled;
        }
    }

    /// <summary>Cancels a paid order that nobody has started on. Its money goes back with <see cref="GiveBack"/>.</summary>
    public void CancelPaid(DateTime utc, ActorType actor, Guid? actorId)
    {
        if (Status != OrderStatus.Paid)
        {
            throw new InvalidOperationException($"Only a paid order nobody has started on can be cancelled with its money back; this one is {Status}.");
        }

        Step(OrderStatus.Cancelled, utc, actor, actorId);
        CheckoutKey = null;
    }

    /// <summary>Adds a refund and holds its amount, whatever the provider will say, so two refunds can't use the same money (D10.4 (4)).</summary>
    public void GiveBack(Refund refund)
    {
        ArgumentNullException.ThrowIfNull(refund);
        if (PaymentStatus == PaymentStatus.Unpaid || refund.AmountMinor < 1 || refund.AmountMinor > TotalMinor - RefundedMinor)
        {
            throw new InvalidOperationException($"{refund.AmountMinor} can't go back of an order that is {PaymentStatus}, with {RefundedMinor} of {TotalMinor} given back.");
        }

        Refunds.Add(refund);
        RefundedMinor += refund.AmountMinor;
    }

    /// <summary>Records what the provider says of a refund: a failed one lets its amount go. Whether that is news.</summary>
    /// <remarks>All its <see cref="Refunds"/> must be loaded.</remarks>
    public bool Settle(Refund refund, RefundStatus status)
    {
        ArgumentNullException.ThrowIfNull(refund);
        // What is through can still fail, days later. What failed stays so, and an old message says nothing new.
        if (status == refund.Status || status == RefundStatus.Pending || refund.Status == RefundStatus.Failed)
        {
            return false;
        }

        refund.Status = status;
        if (!refund.IsOfOrder)
        {
            return true;
        }

        if (status == RefundStatus.Failed)
        {
            RefundedMinor -= refund.AmountMinor;
        }

        var through = Refunds.Where(other => other is { IsOfOrder: true, Status: RefundStatus.Succeeded }).Sum(other => other.AmountMinor);
        PaymentStatus = through == 0 ? PaymentStatus.Paid : through < TotalMinor ? PaymentStatus.PartiallyRefunded : PaymentStatus.Refunded;
        return true;
    }

    /// <summary>Marks a payment that pays for nothing, and starts giving all of it back.</summary>
    public void ReturnUnused(Payment payment, TradingDay day)
    {
        ArgumentNullException.ThrowIfNull(payment);
        payment.Status = PaymentState.Unused;
        Refunds.Add(new() { PaymentId = payment.Id, AmountMinor = payment.AmountMinor, Reason = RefundReason.UnusedPayment, BusinessDate = day.BusinessDate, LocalHour = day.LocalHour });
    }

    /// <summary>Takes one of the steps of <see cref="OrderSteps"/>; a delivery's job goes along with it (D25.3).</summary>
    /// <remarks>
    /// Its <see cref="DeliveryJobs"/> must be loaded, and to cancel it what <see cref="CancelUnpaid"/> asks.
    /// </remarks>
    public void MoveTo(OrderStatus status, DateTime utc, ActorType actor, Guid? actorId)
    {
        if (!OrderSteps.After(Status, Type).Contains(status))
        {
            throw new InvalidOperationException($"A {Type} order can't go from {Status} to {status}.");
        }

        if (status == OrderStatus.Cancelled)
        {
            CancelUnpaid(utc, actor, actorId);
            return;
        }

        Step(status, utc, actor, actorId);
        if (status == OrderStatus.OutForDelivery)
        {
            DeliveryJobs.Add(new() { Status = DeliveryStatus.OutForDelivery, OutAtUtc = utc });
        }
        else if (status == OrderStatus.Delivered && DeliveryJobs.Find(job => job.Status == DeliveryStatus.OutForDelivery) is { } job)
        {
            job.Status = DeliveryStatus.Delivered;
            job.DeliveredAtUtc = utc;
        }
    }

    private void Step(OrderStatus to, DateTime utc, ActorType actor, Guid? actorId = null)
    {
        History.Add(new() { From = Status, To = to, AtUtc = utc, ActorType = actor, ActorId = actorId });
        Status = to;
    }
}
