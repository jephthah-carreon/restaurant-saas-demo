namespace Demo.Platform.Access;

/// <summary>A row that belongs to one store: a store-scoped member sees and changes it only in their stores (D6.4).</summary>
public interface IStoreOwned
{
    Guid StoreId { get; }
}

/// <summary>The stores the scope may see and change.</summary>
public interface IStoreScopeContext
{
    /// <summary>All stores unless a signed-in member's scope was set: jobs, platform code and storefront visitors see every store.</summary>
    StoreScope Current { get; }
}

/// <summary>The scope's store scope, set once by the request pipeline from the signed-in member's access.</summary>
public sealed class StoreScopeContext : IStoreScopeContext
{
    private bool _set;

    public StoreScope Current { get; private set; } = StoreScope.All;

    /// <exception cref="InvalidOperationException">The scope's store scope is already set.</exception>
    public void Use(StoreScope scope)
    {
        if (_set)
        {
            throw new InvalidOperationException("This scope's store scope is already set; a scope serves one member.");
        }

        Current = scope;
        _set = true;
    }
}
