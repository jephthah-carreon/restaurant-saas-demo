using Demo.Data;
using Demo.Platform.Ordering;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Demo.Features.Ordering;

/// <summary>The times a store offers for a scheduled pickup (D1.12), and the room left in each.</summary>
public static class PickupTimes
{
    /// <summary>
    /// The slots left in the trading day of <paramref name="utc"/>: while the store is open, and no sooner than an order can
    /// be made. They start at the same minutes of every hour on the store's clock.
    /// </summary>
    public static IReadOnlyList<DateTime> Of(Store store, StoreOrderingSettings settings, IReadOnlyList<StoreOpeningPeriod> hours, DateTime utc)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(settings);
        if (!settings.Accepts(OrderSource.Web, OrderType.Pickup, isScheduled: true))
        {
            return [];
        }

        var today = store.TradingDayAt(utc).BusinessDate;
        var earliest = utc.AddMinutes(settings.PrepMinutes);
        var offset = TimeZoneInfo.FindSystemTimeZoneById(store.TimeZone).GetUtcOffset(earliest).Ticks;
        var step = TimeSpan.FromMinutes(settings.SlotMinutes).Ticks;
        var first = new DateTime(((earliest.Ticks + offset + step - 1) / step * step) - offset, DateTimeKind.Utc);
        var times = new List<DateTime>();
        for (var slot = first; store.TradingDayAt(slot).BusinessDate <= today; slot = slot.AddTicks(step))
        {
            if (OpeningHours.IsOpenAt(hours, store.TimeZone, slot))
            {
                times.Add(slot);
            }
        }

        return times;
    }

    /// <summary>
    /// The same without the slots that are full, not counting the orders in <paramref name="ignoring"/>. Only true until
    /// someone else orders, unless the store's turn is held.
    /// </summary>
    public static async Task<IReadOnlyList<DateTime>> PickupTimesWithRoomAsync(
        this DemoDbContext db,
        Store store,
        StoreOrderingSettings settings,
        DateTime utc,
        IReadOnlyCollection<Guid> ignoring,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(settings);
        var hours = await db.StoreOpeningPeriods.AsNoTracking().Where(period => period.StoreId == store.Id).ToListAsync(cancellationToken);
        var times = Of(store, settings, hours, utc);
        if (times.Count == 0)
        {
            return times;
        }

        var first = times[0];
        var taken = await db.Orders
            .Where(order => order.StoreId == store.Id && order.PickupAtUtc >= first && !ignoring.Contains(order.Id)
                && order.Status != OrderStatus.Cancelled && order.Status != OrderStatus.Expired)
            .Select(order => order.PickupAtUtc!.Value)
            .ToListAsync(cancellationToken);
        // Counted by the slot's length, not its start: orders from before the length changed still take up room.
        return [.. times.Where(time => taken.Count(at => at >= time && at < time.AddMinutes(settings.SlotMinutes)) < settings.OrdersPerSlot)];
    }
}
