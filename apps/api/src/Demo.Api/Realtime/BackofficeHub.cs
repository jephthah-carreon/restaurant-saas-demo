using Demo.Api.Access;
using Demo.Data;
using Demo.Platform.Access;
using Demo.Platform.Ordering;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Realtime;

/// <summary>What a back office page hears. A message only says that something changed; the page reads it again.</summary>
public interface IBackofficeClient
{
    Task OrderChanged(StaffOrderMessage message);
}

/// <summary>An order of the store watched is new or changed.</summary>
public sealed record StaffOrderMessage(Guid StoreId, Guid OrderId, int Number, OrderStatus Status, string Etag);

/// <summary>Live changes for signed-in staff and support sessions (D11.1).</summary>
internal sealed class BackofficeHub(DemoDbContext db) : Hub<IBackofficeClient>
{
    /// <summary>Hears of a store's orders from now on; <see langword="false"/> when the member can't see them.</summary>
    public async Task<bool> WatchOrders(Guid storeId)
    {
        var access = LiveConnectionFilter.Of(Context).Access;
        if (access?.Has(Permissions.Orders.Read) != true
            || !await db.StoresOf(access).AnyAsync(store => store.Id == storeId, Context.ConnectionAborted))
        {
            return false;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, OrdersOf(storeId), Context.ConnectionAborted);
        return true;
    }

    public Task StopWatchingOrders(Guid storeId) => Groups.RemoveFromGroupAsync(Context.ConnectionId, OrdersOf(storeId), Context.ConnectionAborted);

    /// <summary>Everyone watching the store's orders. A store's id belongs to one restaurant.</summary>
    public static string OrdersOf(Guid storeId) => $"store:{storeId:N}:orders";
}
