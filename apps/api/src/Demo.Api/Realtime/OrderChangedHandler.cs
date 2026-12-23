using Demo.Api.Concurrency;
using Demo.Data;
using Demo.Platform.Messaging;
using Demo.Platform.Ordering;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Realtime;

/// <summary>Tells the store's staff and the customer that an order changed, with how it is by now.</summary>
internal sealed class OrderChangedHandler(
    DemoDbContext db,
    IHubContext<BackofficeHub, IBackofficeClient> staff,
    IHubContext<StorefrontHub, IStorefrontClient> customers,
    LiveConnections connections) : IOutboxHandler<OrderChanged>
{
    public async Task HandleAsync(OrderChanged message, CancellationToken cancellationToken)
    {
        var order = await db.Orders
            .Where(row => row.Id == message.OrderId)
            .Select(row => new { row.Id, row.StoreId, row.Number, row.Status, row.RowVersion })
            .SingleOrDefaultAsync(cancellationToken);
        if (order is null)
        {
            return;
        }

        await staff.Clients.Group(BackofficeHub.OrdersOf(order.StoreId))
            .OrderChanged(new(order.StoreId, order.Id, order.Number, order.Status, ETags.For(order.RowVersion)));
        await customers.Clients.Group(StorefrontHub.OrderOf(order.Id)).OrderChanged(new(order.Status));
        if (OrderSteps.IsFinished(order.Status))
        {
            connections.StopFollowing(order.Id);
        }
    }
}
