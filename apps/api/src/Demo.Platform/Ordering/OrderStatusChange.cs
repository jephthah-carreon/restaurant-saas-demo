using Demo.Platform.Audit;
using Demo.Platform.Tenancy;

namespace Demo.Platform.Ordering;

/// <summary>A step in an order's life, kept for good (D9.4 (6)): it feeds live tracking and preparation times.</summary>
public sealed class OrderStatusChange : ITenantOwned, IWrittenOnce
{
    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    public Guid OrderId { get; init; }

    /// <summary><see langword="null"/> for the first one.</summary>
    public OrderStatus? From { get; init; }

    public required OrderStatus To { get; init; }

    public required DateTime AtUtc { get; init; }

    public required ActorType ActorType { get; init; }

    /// <summary>The staff member or device, when one did it.</summary>
    public Guid? ActorId { get; init; }
}
