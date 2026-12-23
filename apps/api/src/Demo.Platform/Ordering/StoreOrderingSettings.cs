using Demo.Platform.Access;
using Demo.Platform.Data;
using Demo.Platform.Tenancy;

namespace Demo.Platform.Ordering;

/// <summary>
/// Which orders one store takes, by source and type (D1.12a), and how fast it makes them. Only possible orders have a
/// switch: a POS or a kiosk never delivers. A store without a row uses <see cref="Default"/>.
/// </summary>
public sealed class StoreOrderingSettings : IHasStandardColumns, ITenantOwned, IStoreOwned
{
    public const int MinPrepMinutes = 5;

    public const int MaxPrepMinutes = 120;

    public const int MaxOrdersPerSlot = 100;

    /// <summary>The slot lengths a store can choose: each divides an hour, so slots start at the same minutes every hour.</summary>
    public static IReadOnlyList<int> SlotLengths { get; } = [10, 15, 20, 30, 60];

    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    public Guid StoreId { get; init; }

    /// <summary>The storefront takes pickup orders for as soon as possible.</summary>
    public bool WebPickup { get; set; } = true;

    /// <summary>The storefront takes pickup orders for a chosen time; needs <see cref="WebPickup"/>.</summary>
    public bool WebScheduledPickup { get; set; } = true;

    public bool WebDelivery { get; set; }

    /// <summary>Guests order from their table with its QR code.</summary>
    public bool WebTable { get; set; }

    public bool PosDineIn { get; set; } = true;

    public bool PosPickup { get; set; } = true;

    public bool KioskDineIn { get; set; } = true;

    public bool KioskPickup { get; set; } = true;

    /// <summary>How long an order takes to make.</summary>
    public int PrepMinutes { get; set; } = 20;

    /// <summary>The length of a pickup slot, one of <see cref="SlotLengths"/>.</summary>
    public int SlotMinutes { get; set; } = 15;

    /// <summary>How many scheduled orders one slot takes.</summary>
    public int OrdersPerSlot { get; set; } = 10;

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    /// <summary>The settings of a store nobody has saved settings for.</summary>
    public static StoreOrderingSettings Default(Guid storeId) => new() { StoreId = storeId };

    /// <summary>Whether the store takes such an order. One that isn't possible at all is never taken.</summary>
    public bool Accepts(OrderSource source, OrderType type, bool isScheduled) => (source, type, isScheduled) switch
    {
        (OrderSource.Web, OrderType.Pickup, false) => WebPickup,
        (OrderSource.Web, OrderType.Pickup, true) => WebScheduledPickup,
        (OrderSource.Web, OrderType.Delivery, false) => WebDelivery,
        (OrderSource.Web, OrderType.DineIn, false) => WebTable,
        (OrderSource.Pos, OrderType.DineIn, false) => PosDineIn,
        (OrderSource.Pos, OrderType.Pickup, false) => PosPickup,
        (OrderSource.Kiosk, OrderType.DineIn, false) => KioskDineIn,
        (OrderSource.Kiosk, OrderType.Pickup, false) => KioskPickup,
        _ => false,
    };
}
