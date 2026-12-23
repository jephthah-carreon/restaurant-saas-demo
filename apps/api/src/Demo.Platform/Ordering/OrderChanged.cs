using Demo.Platform.Messaging;

namespace Demo.Platform.Ordering;

/// <summary>An order is new or changed. It says no more than which one, so whoever hears it reads how the order is by then.</summary>
public sealed record OrderChanged(Guid OrderId) : IOutboxMessage
{
    public static string MessageType => "order.changed";
}
