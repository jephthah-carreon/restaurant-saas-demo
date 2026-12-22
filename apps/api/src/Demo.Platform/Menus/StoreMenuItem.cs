using Demo.Platform.Access;
using Demo.Platform.Data;
using Demo.Platform.Tenancy;

namespace Demo.Platform.Menus;

/// <summary>What one store changes about a menu item (D9.3). Without a row, or with a field left empty, it follows the shared menu.</summary>
public sealed class StoreMenuItem : IHasStandardColumns, ITenantOwned, IStoreOwned
{
    public const int MaxSortOrder = 1000;

    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    public Guid StoreId { get; init; }

    public Guid MenuItemId { get; init; }

    /// <summary>The store's own price, in the tenant's currency; <see langword="null"/> uses the item's base price.</summary>
    public decimal? Price { get; set; }

    /// <summary>The store doesn't offer the item.</summary>
    public bool IsHidden { get; set; }

    /// <summary>The item's place in each of its categories at this store, lowest first; <see langword="null"/> uses the shared place.</summary>
    public int? SortOrder { get; set; }

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];
}
