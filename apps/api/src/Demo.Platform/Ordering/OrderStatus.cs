namespace Demo.Platform.Ordering;

/// <summary>Where an order is on its way to the customer. The payment has a status of its own (D9.4 (5)).</summary>
public enum OrderStatus
{
    AwaitingPayment,
    Paid,
    Preparing,
    Ready,

    /// <summary>Handed over to the customer.</summary>
    Completed,

    OutForDelivery,
    Delivered,
    Cancelled,

    /// <summary>Nobody paid in time.</summary>
    Expired,
}

/// <summary>What has been paid for an order, and given back.</summary>
public enum PaymentStatus
{
    Unpaid,
    Paid,
    PartiallyRefunded,
    Refunded,
}
