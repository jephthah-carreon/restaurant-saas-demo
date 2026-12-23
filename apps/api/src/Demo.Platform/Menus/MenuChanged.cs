using Demo.Platform.Messaging;

namespace Demo.Platform.Menus;

/// <summary>
/// Something a customer sees of a store is different: its menu, prices, what is sold out, its hours, or how it takes
/// orders and payments. It says only where, so whoever hears it reads the menu as it is by then.
/// </summary>
/// <param name="StoreId">The store; <see langword="null"/> for every store of the restaurant.</param>
/// <param name="InStoreList">The list of stores shows something else too: a name, or who is open.</param>
public sealed record MenuChanged(Guid? StoreId, bool InStoreList) : IOutboxMessage
{
    public static string MessageType => "menu.changed";
}
