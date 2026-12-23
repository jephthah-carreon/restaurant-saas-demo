using Demo.Data;
using Demo.Platform.Menus;
using Demo.Platform.Messaging;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Realtime;

/// <summary>Tells the customers looking at a store, or at the list of stores, to read it again.</summary>
internal sealed class MenuChangedHandler(DemoDbContext db, IHubContext<StorefrontHub, IStorefrontClient> customers) : IOutboxHandler<MenuChanged>
{
    public async Task HandleAsync(MenuChanged message, CancellationToken cancellationToken)
    {
        var stores = await db.Stores
            .Where(store => message.StoreId == null || store.Id == message.StoreId)
            .Select(store => new { store.Id, store.TenantId })
            .ToListAsync(cancellationToken);
        if (stores is [])
        {
            return;
        }

        var pages = stores.Select(store => StorefrontHub.MenuOf(store.Id));
        await customers.Clients
            .Groups([.. message.InStoreList ? pages.Append(StorefrontHub.StoresOf(stores[0].TenantId)) : pages])
            .MenuChanged();
    }
}
