using Demo.Api.Storefront;
using Demo.Data;
using Demo.Platform.Identity;
using Demo.Platform.Ordering;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Realtime;

/// <summary>What a customer's page hears. A message only says that something changed; the page reads it again.</summary>
public interface IStorefrontClient
{
    Task OrderChanged(CustomerOrderMessage message);

    /// <summary>What the store, or the list of stores, shows is different.</summary>
    Task MenuChanged();
}

/// <summary>The order followed is new or changed.</summary>
public sealed record CustomerOrderMessage(OrderStatus Status);

/// <summary>Live changes for customers, who aren't signed in (D11.1). A page follows one store and one order at a time.</summary>
internal sealed class StorefrontHub(DemoDbContext db) : Hub<IStorefrontClient>
{
    /// <summary>Hears of a store's menu from now on; <see langword="false"/> when no store sells at this address.</summary>
    public async Task<bool> WatchStore(string storeSlug)
    {
        var id = await db.SellingStores().Where(store => store.Slug == storeSlug).Select(store => (Guid?)store.Id).SingleOrDefaultAsync(Context.ConnectionAborted);
        await ShowAsync(id is { } storeId ? MenuOf(storeId) : null);
        return id is not null;
    }

    /// <summary>Hears of all the restaurant's stores from now on, for the page that lists them.</summary>
    public Task WatchStores() => ShowAsync(StoresOf(LiveConnectionFilter.Of(Context).TenantId));

    /// <summary>
    /// Hears of the order that this private token belongs to (D10.3); <see langword="false"/> when there is none, or it is
    /// finished. The token is never part of a group's name.
    /// </summary>
    public async Task<bool> WatchOrder(string token)
    {
        var hash = AccountTokens.Hash(token);
        var orders = db.Orders.Where(row => row.TrackingTokenHash == hash);
        await FollowAsync(await orders.Select(row => (Guid?)row.Id).SingleOrDefaultAsync(Context.ConnectionAborted));

        // Read after joining: an order that finishes in between is either seen here or stops being followed by its message.
        if (await orders.Select(row => (OrderStatus?)row.Status).SingleOrDefaultAsync(Context.ConnectionAborted) is { } status
            && !OrderSteps.IsFinished(status))
        {
            return true;
        }

        await FollowAsync(null);
        return false;
    }

    public static string StoresOf(Guid tenantId) => $"tenant:{tenantId:N}:stores";

    public static string MenuOf(Guid storeId) => $"store:{storeId:N}:menu";

    public static string OrderOf(Guid orderId) => $"order:{orderId:N}";

    private async Task FollowAsync(Guid? orderId)
    {
        var connection = LiveConnectionFilter.Of(Context);
        await MoveAsync(connection.OrderId is { } followed ? OrderOf(followed) : null, orderId is { } next ? OrderOf(next) : null);
        connection.OrderId = orderId;
    }

    private async Task ShowAsync(string? group)
    {
        var connection = LiveConnectionFilter.Of(Context);
        await MoveAsync(connection.MenuGroup, group);
        connection.MenuGroup = group;
    }

    private async Task MoveAsync(string? from, string? to)
    {
        if (from is not null && from != to)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, from, Context.ConnectionAborted);
        }

        if (to is not null)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, to, Context.ConnectionAborted);
        }
    }
}
