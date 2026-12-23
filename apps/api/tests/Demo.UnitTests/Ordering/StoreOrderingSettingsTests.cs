using Demo.Platform.Ordering;

namespace Demo.UnitTests.Ordering;

public sealed class StoreOrderingSettingsTests
{
    private static readonly bool[] _nowOrScheduled = [false, true];

    private static readonly (OrderSource Source, OrderType Type, bool IsScheduled)[] _possible =
    [
        (OrderSource.Web, OrderType.Pickup, false),
        (OrderSource.Web, OrderType.Pickup, true),
        (OrderSource.Web, OrderType.Delivery, false),
        (OrderSource.Web, OrderType.DineIn, false),
        (OrderSource.Pos, OrderType.DineIn, false),
        (OrderSource.Pos, OrderType.Pickup, false),
        (OrderSource.Kiosk, OrderType.DineIn, false),
        (OrderSource.Kiosk, OrderType.Pickup, false),
    ];

    /// <summary>Every source, type and time, so a new one is refused until a store can switch it on (D1.12a).</summary>
    private static IEnumerable<(OrderSource Source, OrderType Type, bool IsScheduled)> Every =>
        from source in Enum.GetValues<OrderSource>()
        from type in Enum.GetValues<OrderType>()
        from isScheduled in _nowOrScheduled
        select (source, type, isScheduled);

    [Fact]
    public void A_store_with_everything_on_takes_only_the_possible_orders() =>
        Every.Where(order => Everything(true).Accepts(order.Source, order.Type, order.IsScheduled)).ShouldBe(_possible, ignoreOrder: true);

    [Fact]
    public void A_store_with_everything_off_takes_no_order() =>
        Every.Where(order => Everything(false).Accepts(order.Source, order.Type, order.IsScheduled)).ShouldBeEmpty();

    [Theory]
    [InlineData(nameof(StoreOrderingSettings.WebPickup), OrderSource.Web, OrderType.Pickup, false)]
    [InlineData(nameof(StoreOrderingSettings.WebScheduledPickup), OrderSource.Web, OrderType.Pickup, true)]
    [InlineData(nameof(StoreOrderingSettings.WebDelivery), OrderSource.Web, OrderType.Delivery, false)]
    [InlineData(nameof(StoreOrderingSettings.WebTable), OrderSource.Web, OrderType.DineIn, false)]
    [InlineData(nameof(StoreOrderingSettings.PosDineIn), OrderSource.Pos, OrderType.DineIn, false)]
    [InlineData(nameof(StoreOrderingSettings.PosPickup), OrderSource.Pos, OrderType.Pickup, false)]
    [InlineData(nameof(StoreOrderingSettings.KioskDineIn), OrderSource.Kiosk, OrderType.DineIn, false)]
    [InlineData(nameof(StoreOrderingSettings.KioskPickup), OrderSource.Kiosk, OrderType.Pickup, false)]
    public void Each_switch_decides_one_kind_of_order(string name, OrderSource source, OrderType type, bool isScheduled)
    {
        var settings = Everything(false);

        typeof(StoreOrderingSettings).GetProperty(name)!.SetValue(settings, true);

        Every.Where(order => settings.Accepts(order.Source, order.Type, order.IsScheduled)).ShouldBe([(source, type, isScheduled)]);
    }

    [Fact]
    public void A_store_nobody_has_set_up_takes_pickup_and_in_store_orders()
    {
        var store = Guid.NewGuid();
        var settings = StoreOrderingSettings.Default(store);

        settings.StoreId.ShouldBe(store);
        Every.Where(order => settings.Accepts(order.Source, order.Type, order.IsScheduled))
            .ShouldBe(_possible.Where(order => order is not (OrderSource.Web, OrderType.Delivery or OrderType.DineIn, _)), ignoreOrder: true);
        (settings.PrepMinutes, settings.SlotMinutes, settings.OrdersPerSlot).ShouldBe((20, 15, 10));
    }

    private static StoreOrderingSettings Everything(bool on) => new()
    {
        WebPickup = on,
        WebScheduledPickup = on,
        WebDelivery = on,
        WebTable = on,
        PosDineIn = on,
        PosPickup = on,
        KioskDineIn = on,
        KioskPickup = on,
    };
}
