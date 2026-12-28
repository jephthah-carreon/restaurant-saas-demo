using Demo.Api.Text;
using Demo.Features.Ordering;
using Demo.Platform.Audit;
using Demo.Platform.Monetary;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;

namespace Demo.Api.Orders;

/// <summary>One page of a store's orders, newest first.</summary>
/// <param name="StoreId">The store.</param>
/// <param name="StoreName">Its name.</param>
/// <param name="Orders">The orders.</param>
/// <param name="NextCursor">Pass as <c>cursor</c> for the next page; null on the last page.</param>
public sealed record OrderPageResponse(Guid StoreId, string StoreName, IReadOnlyList<OrderSummaryResponse> Orders, string? NextCursor);

/// <summary>An order in a list.</summary>
/// <param name="Id">The order.</param>
/// <param name="Number">What people call it by; it starts again at 1 every trading day.</param>
/// <param name="BusinessDate">The trading day it counts towards.</param>
/// <param name="PlacedAt">When it was placed.</param>
/// <param name="Source">Where it comes from.</param>
/// <param name="Type">How the customer gets it.</param>
/// <param name="Status">Where it is.</param>
/// <param name="PaymentStatus">What has been paid, or given back.</param>
/// <param name="RefundFailed">Whether a refund failed and no later one took its place, so the customer still has to get the money.</param>
/// <param name="CustomerName">Who ordered; null when nobody gave a name or it was erased.</param>
/// <param name="DetailsErased">Whether the customer's details were erased.</param>
/// <param name="TableNumber">The table to bring it to.</param>
/// <param name="PickupAt">When the customer wants to pick it up; null for as soon as possible.</param>
/// <param name="Total">What the customer pays.</param>
/// <param name="Etag">Its version.</param>
public sealed record OrderSummaryResponse(
    Guid Id,
    int Number,
    DateOnly BusinessDate,
    DateTimeOffset PlacedAt,
    OrderSource Source,
    OrderType Type,
    OrderStatus Status,
    PaymentStatus PaymentStatus,
    bool RefundFailed,
    string? CustomerName,
    bool DetailsErased,
    string? TableNumber,
    DateTimeOffset? PickupAt,
    Money Total,
    string Etag);

/// <summary>What a store still has work on.</summary>
/// <param name="StoreId">The store.</param>
/// <param name="StoreName">Its name.</param>
/// <param name="CanChange">Whether you can move its orders along.</param>
/// <param name="ReadOnlyReason">Why you can't; null when you can.</param>
/// <param name="Orders">The orders, the longest waiting first.</param>
/// <param name="HasMore">Whether there are more than these: only the ones that wait longest and the newest are here.</param>
/// <param name="FailedRefunds">How many orders of the last 60 days have a refund that failed, where the customer still has to get the money.</param>
public sealed record KitchenResponse(
    Guid StoreId, string StoreName, bool CanChange, string? ReadOnlyReason, IReadOnlyList<KitchenOrderResponse> Orders, bool HasMore, int FailedRefunds);

/// <summary>A paid order to make or hand over.</summary>
/// <param name="Id">The order.</param>
/// <param name="Number">What people call it by.</param>
/// <param name="Source">Where it comes from.</param>
/// <param name="Type">How the customer gets it.</param>
/// <param name="Status">Where it is.</param>
/// <param name="PlacedAt">When it was placed.</param>
/// <param name="PaidAt">When it was paid, which is when the kitchen got it.</param>
/// <param name="StatusSince">When it got its status.</param>
/// <param name="PickupAt">When the customer wants to pick it up; null for as soon as possible.</param>
/// <param name="CustomerName">Who ordered.</param>
/// <param name="TableNumber">The table to bring it to.</param>
/// <param name="Instructions">What the customer wants the store to know.</param>
/// <param name="Lines">What to make, without its charges.</param>
/// <param name="NextStatuses">The statuses it can be given next.</param>
/// <param name="Etag">Its version.</param>
public sealed record KitchenOrderResponse(
    Guid Id,
    int Number,
    OrderSource Source,
    OrderType Type,
    OrderStatus Status,
    DateTimeOffset PlacedAt,
    DateTimeOffset PaidAt,
    DateTimeOffset StatusSince,
    DateTimeOffset? PickupAt,
    string? CustomerName,
    string? TableNumber,
    string? Instructions,
    IReadOnlyList<KitchenLineResponse> Lines,
    IReadOnlyList<OrderStatus> NextStatuses,
    string Etag);

/// <summary>Something to make.</summary>
/// <param name="Id">The line.</param>
/// <param name="Kind">Whether it is an item, a combo or a part of one.</param>
/// <param name="ParentLineId">The combo a part belongs to.</param>
/// <param name="Name">Its name when it was sold.</param>
/// <param name="Quantity">How many.</param>
/// <param name="GivenBack">How many of them the customer got the money back for.</param>
/// <param name="Options">The choices made for it.</param>
public sealed record KitchenLineResponse(
    Guid Id, OrderLineKind Kind, Guid? ParentLineId, string Name, int Quantity, int GivenBack, IReadOnlyList<string> Options);

/// <summary>Everything about an order. Its customer's details are null once erased.</summary>
/// <param name="Id">The order.</param>
/// <param name="StoreId">The store.</param>
/// <param name="StoreName">Its name.</param>
/// <param name="Number">What people call it by; it starts again at 1 every trading day.</param>
/// <param name="BusinessDate">The trading day it counts towards.</param>
/// <param name="PlacedAt">When it was placed.</param>
/// <param name="Source">Where it comes from.</param>
/// <param name="Type">How the customer gets it.</param>
/// <param name="Status">Where it is.</param>
/// <param name="PaymentStatus">What has been paid, or given back.</param>
/// <param name="PickupAt">When the customer wants to pick it up; null for as soon as possible.</param>
/// <param name="TableNumber">The table to bring it to.</param>
/// <param name="Customer">Who ordered.</param>
/// <param name="Address">Where a delivery goes; null for any other order.</param>
/// <param name="Instructions">What the customer wants the store or the driver to know.</param>
/// <param name="DetailsErased">Whether the customer's details were erased.</param>
/// <param name="Lines">What was sold, charges such as the delivery fee included.</param>
/// <param name="Discounts">What was taken off.</param>
/// <param name="Taxes">Each tax on the whole order.</param>
/// <param name="PricesIncludeTax">Whether the taxes are inside the amounts, not on top.</param>
/// <param name="Subtotal">The items, before charges, discounts, tax and tip.</param>
/// <param name="Charges">What the store charges besides the food.</param>
/// <param name="Discount">All discounts together.</param>
/// <param name="Tax">All taxes together.</param>
/// <param name="Tip">The tip.</param>
/// <param name="Total">What the customer pays.</param>
/// <param name="Refunded">What was given back, or is on its way back.</param>
/// <param name="Refunds">What was given back, in order: the ones on their way and the ones that failed too.</param>
/// <param name="Payments">The payments made or started for it.</param>
/// <param name="History">Every status it had, in order.</param>
/// <param name="NextStatuses">The statuses it can be given next.</param>
/// <param name="CanChange">Whether you can give it one.</param>
/// <param name="ReadOnlyReason">Why you can't; null when you can.</param>
/// <param name="CanDiscount">Whether you can take something off: it isn't paid yet, and you have the permission.</param>
/// <param name="CanRefund">Whether you can give money back: some of what was paid is left, and you have the permission.</param>
/// <param name="CanCancel">Whether a full refund can cancel it: it is paid, nobody has started on it, and you have the permission. Also when all of its money went back before.</param>
/// <param name="Etag">Its version, to send in If-Match when taking something off or giving money back.</param>
public sealed record OrderResponse(
    Guid Id,
    Guid StoreId,
    string StoreName,
    int Number,
    DateOnly BusinessDate,
    DateTimeOffset PlacedAt,
    OrderSource Source,
    OrderType Type,
    OrderStatus Status,
    PaymentStatus PaymentStatus,
    DateTimeOffset? PickupAt,
    string? TableNumber,
    OrderCustomerResponse Customer,
    OrderAddressResponse? Address,
    string? Instructions,
    bool DetailsErased,
    IReadOnlyList<OrderLineResponse> Lines,
    IReadOnlyList<OrderDiscountResponse> Discounts,
    IReadOnlyList<OrderTaxResponse> Taxes,
    bool PricesIncludeTax,
    Money Subtotal,
    Money Charges,
    Money Discount,
    Money Tax,
    Money Tip,
    Money Total,
    Money Refunded,
    IReadOnlyList<OrderRefundResponse> Refunds,
    IReadOnlyList<OrderPaymentResponse> Payments,
    IReadOnlyList<OrderStepResponse> History,
    IReadOnlyList<OrderStatus> NextStatuses,
    bool CanChange,
    string? ReadOnlyReason,
    bool CanDiscount,
    bool CanRefund,
    bool CanCancel,
    string Etag);

/// <summary>Who ordered.</summary>
/// <param name="Name">Their name.</param>
/// <param name="Email">Their email address.</param>
/// <param name="Phone">Their phone number.</param>
public sealed record OrderCustomerResponse(string? Name, string? Email, string? Phone);

/// <summary>Where a delivery goes.</summary>
/// <param name="Line1">Street and number.</param>
/// <param name="Line2">Flat, floor or building.</param>
/// <param name="City">The city or suburb.</param>
/// <param name="Region">The state.</param>
/// <param name="PostalCode">The postal code.</param>
public sealed record OrderAddressResponse(string? Line1, string? Line2, string? City, string? Region, string? PostalCode);

/// <summary>A line of an order, as it was sold. A combo's amounts include its parts, whose own are their shares of them.</summary>
/// <param name="Id">The line.</param>
/// <param name="Kind">What it is for.</param>
/// <param name="ParentLineId">The combo a part belongs to.</param>
/// <param name="Name">Its name when it was sold.</param>
/// <param name="Quantity">How many.</param>
/// <param name="Options">The choices made for it.</param>
/// <param name="UnitPrice">The price of one, with its choices.</param>
/// <param name="Total">The price of all of them, before its discount.</param>
/// <param name="Discount">Its share of the order's discounts.</param>
public sealed record OrderLineResponse(
    Guid Id, OrderLineKind Kind, Guid? ParentLineId, string Name, int Quantity, IReadOnlyList<string> Options, Money UnitPrice, Money Total, Money Discount);

/// <summary>A discount on an order.</summary>
/// <param name="Kind">Where it comes from.</param>
/// <param name="Code">The promo code.</param>
/// <param name="Reason">Why a staff member gave it.</param>
/// <param name="Amount">The amount off.</param>
public sealed record OrderDiscountResponse(OrderDiscountKind Kind, string? Code, string? Reason, Money Amount);

/// <summary>Something to take off an unpaid order.</summary>
public sealed record OrderDiscountRequest
{
    /// <summary>The percent off what the items come to now, from 1 to 100. Send this or an amount.</summary>
    public int? Percent { get; init; }

    /// <summary>The amount off the items, before tax where the tax comes on top. Send this or a percent.</summary>
    public Money? AmountOff { get; init; }

    /// <summary>Why, in up to 160 characters. Required. It goes in the audit log.</summary>
    [VisitorText("a reason", SharedText.MaxNoteLength)]
    public string? Reason { get; init; }
}

/// <summary>Money given back.</summary>
/// <param name="Id">The refund.</param>
/// <param name="Status"><c>pending</c> until the payment provider confirms it, and <c>failed</c> when the money stayed with the restaurant.</param>
/// <param name="Amount">All of it, tax and tip included.</param>
/// <param name="Tax">The tax in it.</param>
/// <param name="Tip">The tip in it.</param>
/// <param name="Reason">Why; <c>unusedPayment</c> is a payment that came too late, which goes back by itself and isn't in the order's own refunded amount.</param>
/// <param name="Note">More about the reason.</param>
/// <param name="At">When it was asked for.</param>
/// <param name="ByName">The staff member who gave it; null when it went back by itself.</param>
/// <param name="Lines">Each line's part of it.</param>
public sealed record OrderRefundResponse(
    Guid Id,
    RefundStatus Status,
    Money Amount,
    Money Tax,
    Money Tip,
    RefundReason Reason,
    string? Note,
    DateTimeOffset At,
    string? ByName,
    IReadOnlyList<OrderRefundLineResponse> Lines);

/// <summary>A line's part of a refund.</summary>
/// <param name="LineId">The line.</param>
/// <param name="Quantity">How many; 0 for its share of an amount.</param>
/// <param name="Amount">What went back for it, tax included. For a combo it has the amounts of its parts in it, which are listed as well: to add the lines up, leave out each part whose combo is listed.</param>
public sealed record OrderRefundLineResponse(Guid LineId, int Quantity, Money Amount);

/// <summary>What a refund would give back.</summary>
/// <param name="Amount">All of it, tax and tip included.</param>
/// <param name="Tax">The tax in it.</param>
/// <param name="Tip">The tip in it.</param>
/// <param name="Lines">Each line's part of it.</param>
public sealed record OrderRefundPreviewResponse(Money Amount, Money Tax, Money Tip, IReadOnlyList<OrderRefundLineResponse> Lines);

/// <summary>Money to give back for a paid order.</summary>
public sealed record OrderRefundRequest
{
    /// <summary><c>full</c> for all that is left, the tip too; <c>lines</c> or <c>amount</c> for a part. Required.</summary>
    public RefundKind? Kind { get; init; }

    /// <summary>For <c>lines</c>: which, and how many of each. Each goes back with its discount and tax share, and a combo with what is left of its parts.</summary>
    public IReadOnlyList<OrderRefundLineRequest>? Lines { get; init; }

    /// <summary>For <c>amount</c>: how much, tax included and without the tip. It is shared over the lines and taxes.</summary>
    public Money? Amount { get; init; }

    /// <summary>For <c>lines</c> or <c>amount</c>: how much of the tip to give back as well. It can also go back alone.</summary>
    public Money? Tip { get; init; }

    /// <summary>Why. Required, and never <c>unusedPayment</c>.</summary>
    public RefundReason? Reason { get; init; }

    /// <summary>More about it, in up to 160 characters. The customer doesn't see it.</summary>
    [VisitorText("a note", SharedText.MaxNoteLength)]
    public string? Note { get; init; }

    /// <summary>Whether to cancel the order with it: only with <c>full</c>, and before anyone started to prepare it.</summary>
    public bool CancelOrder { get; init; }
}

/// <summary>A line to give back.</summary>
public sealed record OrderRefundLineRequest
{
    /// <summary>The line.</summary>
    public Guid LineId { get; init; }

    /// <summary>How many, from 1 to what is left of it.</summary>
    public int Quantity { get; init; }
}

/// <summary>A tax on the whole order.</summary>
/// <param name="Name">Its name on the receipt.</param>
/// <param name="Rate">The rate, such as 0.0825.</param>
/// <param name="Amount">The tax.</param>
public sealed record OrderTaxResponse(string Name, decimal Rate, Money Amount);

/// <summary>A payment made or started for an order. Never holds a card number.</summary>
/// <param name="State">Where it is.</param>
/// <param name="Amount">The amount asked.</param>
/// <param name="Method">How it was paid, such as card.</param>
/// <param name="CardBrand">The card's brand.</param>
/// <param name="CardLast4">The card's last four digits.</param>
/// <param name="PaidAt">When the money was taken.</param>
public sealed record OrderPaymentResponse(PaymentState State, Money Amount, string? Method, string? CardBrand, string? CardLast4, DateTimeOffset? PaidAt);

/// <summary>A step in an order's life.</summary>
/// <param name="To">The status it got.</param>
/// <param name="At">When.</param>
/// <param name="ActorType">What kind of actor did it.</param>
/// <param name="ActorName">The staff member's name, or Platform Support; null for anyone else.</param>
public sealed record OrderStepResponse(OrderStatus To, DateTimeOffset At, ActorType ActorType, string? ActorName);

/// <summary>The status to give an order.</summary>
public sealed record OrderStatusRequest
{
    /// <summary>The status it should have.</summary>
    public OrderStatus? Status { get; init; }

    /// <summary>The status it had when you looked. When someone moved it since, the answer is 409 <c>order.moved</c>.</summary>
    public OrderStatus? ExpectedStatus { get; init; }
}

/// <summary>Where an order is, sent back with a change it refused.</summary>
/// <param name="Status">The status it has now.</param>
/// <param name="Since">When it got it.</param>
/// <param name="ActorName">The staff member who gave it that, or Platform Support; null for anyone else.</param>
/// <param name="Etag">Its version.</param>
public sealed record OrderStandingResponse(OrderStatus Status, DateTimeOffset Since, string? ActorName, string Etag);
