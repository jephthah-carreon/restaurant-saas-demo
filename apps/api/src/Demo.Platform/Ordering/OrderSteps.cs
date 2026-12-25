namespace Demo.Platform.Ordering;

/// <summary>
/// Which status staff can give an order next (D9.4 (5)). Getting paid isn't one of these: only the payment provider can
/// say so. Cancelling a paid order isn't either, since its money goes back with it (D10.4 (3)).
/// </summary>
public static class OrderSteps
{
    /// <summary>The statuses of an order that a store still has work on: paid, and not with the customer yet.</summary>
    public static IReadOnlyList<OrderStatus> InProgress { get; } =
        [OrderStatus.Paid, OrderStatus.Preparing, OrderStatus.Ready, OrderStatus.OutForDelivery];

    /// <summary>The statuses in which nothing more happens to an order.</summary>
    public static IReadOnlyList<OrderStatus> Finished { get; } =
        [OrderStatus.Completed, OrderStatus.Delivered, OrderStatus.Cancelled, OrderStatus.Expired];

    public static bool IsFinished(OrderStatus status) => Finished.Contains(status);

    public static IReadOnlyList<OrderStatus> After(OrderStatus status, OrderType type) => status switch
    {
        OrderStatus.AwaitingPayment => [OrderStatus.Cancelled],
        OrderStatus.Paid => [OrderStatus.Preparing],
        OrderStatus.Preparing => [OrderStatus.Ready],
        OrderStatus.Ready => type == OrderType.Delivery ? [OrderStatus.OutForDelivery] : [OrderStatus.Completed],
        OrderStatus.OutForDelivery when type == OrderType.Delivery => [OrderStatus.Delivered],
        _ => [],
    };
}
