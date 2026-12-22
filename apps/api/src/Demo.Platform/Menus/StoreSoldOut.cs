using Demo.Platform.Access;
using Demo.Platform.Data;
using Demo.Platform.Tenancy;

namespace Demo.Platform.Menus;

/// <summary>
/// An item or a modifier option one store has run out of. It is kept apart from <see cref="StoreMenuItem"/> and
/// <see cref="StoreModifierOption"/>, so marking something sold out never clashes with a price edit (D9.3).
/// </summary>
public sealed class StoreSoldOut : IHasStandardColumns, ITenantOwned, IStoreOwned
{
    public Guid Id { get; init; }

    public Guid TenantId { get; init; }

    public Guid StoreId { get; init; }

    /// <summary>The item that is sold out; <see langword="null"/> when it is an option.</summary>
    public Guid? MenuItemId { get; init; }

    /// <summary>The option that is sold out; <see langword="null"/> when it is an item.</summary>
    public Guid? ModifierOptionId { get; init; }

    /// <summary>When it is back in stock by itself; <see langword="null"/> when someone has to say so.</summary>
    public DateTime? UntilUtc { get; set; }

    /// <summary>The member who last marked it; <see langword="null"/> for platform support.</summary>
    public Guid? SetByMembershipId { get; set; }

    public DateTime CreatedAtUtc { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    /// <summary>Whether it is still sold out at <paramref name="nowUtc"/>.</summary>
    public bool IsSoldOutAt(DateTime nowUtc) => UntilUtc is null || UntilUtc > nowUtc;
}
