using Demo.Platform.Access;
using Demo.Platform.Data;
using Demo.Platform.Tenancy;

namespace Demo.Platform.Menus;

/// <summary>What one store changes about a modifier option (D9.3). Without a row, or with no price, it follows the shared menu.</summary>
public sealed class StoreModifierOption : IHasStandardColumns, ITenantOwned, IStoreOwned
{
    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    public Guid StoreId { get; init; }

    public Guid ModifierOptionId { get; init; }

    /// <summary>What the option adds to an item's price at this store; <see langword="null"/> uses the option's own.</summary>
    public decimal? PriceDelta { get; set; }

    /// <summary>The store doesn't offer the option.</summary>
    public bool IsHidden { get; set; }

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];
}
