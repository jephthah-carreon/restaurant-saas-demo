using Demo.Data;
using Microsoft.EntityFrameworkCore;

namespace Demo.Features.Ordering;

/// <summary>The numbers a store calls its orders by: 1, 2, 3 and so on for each trading day.</summary>
public static class OrderNumbers
{
    /// <summary>
    /// Takes the store's turn to place an order, and answers the order's number. Everyone else placing one there waits until
    /// the open transaction ends, so what is checked after this call, such as a pickup slot's room, stays true until then.
    /// </summary>
    public static async Task<int> NextOrderNumberAsync(this DemoDbContext db, Guid storeId, DateOnly businessDate, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        await db.LockUntilCommitAsync($"orders:{storeId}", cancellationToken);
        var last = await db.Orders.Where(order => order.StoreId == storeId && order.BusinessDate == businessDate)
            .MaxAsync(order => (int?)order.Number, cancellationToken);
        return (last ?? 0) + 1;
    }
}
