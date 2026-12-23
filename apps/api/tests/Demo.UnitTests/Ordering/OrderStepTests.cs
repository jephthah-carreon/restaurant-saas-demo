using Demo.Platform.Audit;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;

namespace Demo.UnitTests.Ordering;

/// <summary>Which status can follow which (D9.4 (5)).</summary>
public sealed class OrderStepTests
{
    private static readonly DateTime _noon = new(2026, 12, 23, 18, 0, 0, DateTimeKind.Utc);
    private static readonly Guid _cook = Guid.NewGuid();

    /// <summary>Every step staff can take, written out; any other pair of statuses is refused.</summary>
    private static readonly HashSet<(OrderType, OrderStatus, OrderStatus)> _allowed =
    [
        .. Enum.GetValues<OrderType>().SelectMany(type => new[]
        {
            (type, OrderStatus.AwaitingPayment, OrderStatus.Cancelled),
            (type, OrderStatus.Paid, OrderStatus.Preparing),
            (type, OrderStatus.Preparing, OrderStatus.Ready),
        }),
        (OrderType.DineIn, OrderStatus.Ready, OrderStatus.Completed),
        (OrderType.Pickup, OrderStatus.Ready, OrderStatus.Completed),
        (OrderType.Delivery, OrderStatus.Ready, OrderStatus.OutForDelivery),
        (OrderType.Delivery, OrderStatus.OutForDelivery, OrderStatus.Delivered),
    ];

    public static TheoryData<OrderType, OrderStatus, OrderStatus> EveryPair()
    {
        var pairs = new TheoryData<OrderType, OrderStatus, OrderStatus>();
        foreach (var type in Enum.GetValues<OrderType>())
        {
            foreach (var from in Enum.GetValues<OrderStatus>())
            {
                foreach (var to in Enum.GetValues<OrderStatus>())
                {
                    pairs.Add(type, from, to);
                }
            }
        }

        return pairs;
    }

    [Theory]
    [MemberData(nameof(EveryPair))]
    public void Every_pair_of_statuses_is_allowed_or_refused(OrderType type, OrderStatus from, OrderStatus to)
    {
        var allowed = _allowed.Contains((type, from, to));

        OrderSteps.After(from, type).Contains(to).ShouldBe(allowed);
        if (At(from, type) is not { } order)
        {
            return;
        }

        var steps = order.History.Count;
        if (allowed)
        {
            order.MoveTo(to, _noon, ActorType.StaffMember, _cook);

            order.Status.ShouldBe(to);
            order.History.Count.ShouldBe(steps + 1);
            var step = order.History[^1];
            (step.From, step.To, step.AtUtc, step.ActorType, step.ActorId).ShouldBe((from, to, _noon, ActorType.StaffMember, _cook));
        }
        else
        {
            Should.Throw<InvalidOperationException>(() => order.MoveTo(to, _noon, ActorType.StaffMember, _cook));
            (order.Status, order.History.Count).ShouldBe((from, steps));
        }
    }

    [Fact]
    public void A_delivery_job_follows_the_order()
    {
        var order = At(OrderStatus.Ready, OrderType.Delivery)!;
        order.DeliveryJobs.ShouldBeEmpty();

        order.MoveTo(OrderStatus.OutForDelivery, _noon, ActorType.StaffMember, _cook);

        var job = order.DeliveryJobs.ShouldHaveSingleItem();
        (job.Provider, job.Status, job.OutAtUtc, job.DeliveredAtUtc).ShouldBe((DeliveryProvider.Manual, DeliveryStatus.OutForDelivery, _noon, null));

        order.MoveTo(OrderStatus.Delivered, _noon.AddMinutes(20), ActorType.StaffMember, _cook);

        order.DeliveryJobs.ShouldHaveSingleItem().ShouldBeSameAs(job);
        (job.Status, job.OutAtUtc, job.DeliveredAtUtc).ShouldBe((DeliveryStatus.Delivered, _noon, _noon.AddMinutes(20)));
    }

    [Fact]
    public void Cancelling_an_unpaid_order_ends_its_payments()
    {
        var order = At(OrderStatus.AwaitingPayment, OrderType.Pickup)!;
        order.CheckoutKey = Guid.NewGuid();
        order.Payments.Add(new() { Provider = PaymentProviders.Test, AmountMinor = 100 });

        order.MoveTo(OrderStatus.Cancelled, _noon, ActorType.StaffMember, _cook);

        order.CheckoutKey.ShouldBeNull();
        order.Payments[0].Status.ShouldBe(PaymentState.Cancelled);
    }

    /// <summary>An order that got to a status step by step; <see langword="null"/> where its type never gets.</summary>
    private static Order? At(OrderStatus status, OrderType type)
    {
        var order = new Order
        {
            Number = 1,
            BusinessDate = new(2026, 12, 23),
            LocalHour = 12,
            PlacedAtUtc = _noon,
            Source = OrderSource.Web,
            Type = type,
            MenuId = Guid.NewGuid(),
            Currency = "USD",
            PricesIncludeTax = false,
            SubtotalMinor = 100,
            ChargesMinor = 0,
            TaxMinor = 0,
            TipMinor = 0,
            TotalMinor = 100,
        };
        if (status == OrderStatus.Cancelled)
        {
            order.CancelUnpaid(_noon, ActorType.Customer);
        }
        else if (status != OrderStatus.AwaitingPayment)
        {
            order.MarkPaid(_noon, ActorType.System);
        }

        while (order.Status != status)
        {
            if (OrderSteps.After(order.Status, type) is not [var next, ..])
            {
                return null;
            }

            order.MoveTo(next, _noon, ActorType.System, null);
        }

        return order;
    }
}
