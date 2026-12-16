namespace Demo.Data;

/// <summary>The names of the model's query filters, for turning one off by name.</summary>
public static class QueryFilters
{
    /// <summary>Hides other tenants' rows from tenant-owned tables.</summary>
    public const string Tenant = nameof(Tenant);

    /// <summary>Hides archived rows.</summary>
    public const string Archived = nameof(Archived);

    /// <summary>Hides rows of stores outside a store-scoped member's stores (D6.4).</summary>
    public const string StoreScope = nameof(StoreScope);
}
