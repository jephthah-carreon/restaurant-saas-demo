using System.Collections.Frozen;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;

namespace Demo.Platform.Access;

/// <summary>Where a permission is used: the back office, the point of sale (reserved, not built in v1), or both.</summary>
public enum PermissionSurface
{
    BackOffice,
    Pos,
    Both,
}

/// <summary>
/// One permission in the catalogue (D8.1). <see cref="IsSensitive"/> permissions carry a warning in the role editor, are
/// off limits to support sessions but for one (<see cref="SupportAccess"/>) and are audited when granted; <see cref="Requires"/> lists the permissions a role
/// must also hold for this one to be useful.
/// </summary>
public sealed record PermissionDefinition(string Key, PermissionSurface Surface, bool IsSensitive, IReadOnlyList<string> Requires)
{
    public bool Equals(PermissionDefinition? other) =>
        other is not null
        && Key == other.Key
        && Surface == other.Surface
        && IsSensitive == other.IsSensitive
        && Requires.SequenceEqual(other.Requires, StringComparer.Ordinal);

    public override int GetHashCode() => HashCode.Combine(Key, Surface, IsSensitive, Requires.Count);
}

/// <summary>The permission catalogue, in code (D8.3 (3)): roles store these keys, and system roles take their sets from here.</summary>
public static class PermissionCatalogue
{
    private static readonly PermissionDefinition[] _all =
    [
        Both(Permissions.Orders.Read),
        Both(Permissions.Orders.Manage, Permissions.Orders.Read),
        Both(Permissions.Orders.Discount, Permissions.Orders.Read),
        Both(Permissions.Orders.Refund, Permissions.Orders.Read) with { IsSensitive = true },
        BackOffice(Permissions.Menus.Read),
        BackOffice(Permissions.Menus.Write, Permissions.Menus.Read),
        BackOffice(Permissions.Stores.Read),
        BackOffice(Permissions.Stores.Write, Permissions.Stores.Read),
        BackOffice(Permissions.Stores.HoursWrite, Permissions.Stores.Read),
        BackOffice(Permissions.Stores.TablesWrite, Permissions.Stores.Read),
        BackOffice(Permissions.Devices.Manage, Permissions.Stores.Read),
        BackOffice(Permissions.Discounts.Manage),
        BackOffice(Permissions.Reports.Read),
        BackOffice(Permissions.Staff.Read),
        BackOffice(Permissions.Staff.Write, Permissions.Staff.Read),
        BackOffice(Permissions.Roles.Write, Permissions.Staff.Read),
        BackOffice(Permissions.Settings.Read),
        BackOffice(Permissions.Settings.Write, Permissions.Settings.Read),
        BackOffice(Permissions.Payments.SettingsWrite, Permissions.Settings.Read) with { IsSensitive = true },
        BackOffice(Permissions.Audit.Read) with { IsSensitive = true },
        BackOffice(Permissions.Performance.Run) with { IsSensitive = true },
        BackOffice(Permissions.Customers.Read),
        BackOffice(Permissions.Customers.Erase, Permissions.Customers.Read) with { IsSensitive = true },

        Pos(Permissions.Pos.Access),
        Pos(Permissions.Pos.Approve, Permissions.Pos.Access),
        Pos(Permissions.Orders.Void, Permissions.Pos.Access, Permissions.Orders.Read),
        Pos(Permissions.Orders.Comp, Permissions.Pos.Access, Permissions.Orders.Read),
        Pos(Permissions.Orders.OthersRead, Permissions.Pos.Access, Permissions.Orders.Read),
        Pos(Permissions.Orders.OthersWrite, Permissions.Orders.OthersRead),
        Pos(Permissions.Orders.Transfer, Permissions.Orders.OthersWrite),
        Pos(Permissions.Orders.RefundUnlinked, Permissions.Pos.Access, Permissions.Orders.Refund),
        Pos(Permissions.Payments.Take, Permissions.Pos.Access),
        Pos(Permissions.Payments.Offline, Permissions.Payments.Take),
        Pos(Permissions.Discounts.Custom, Permissions.Pos.Access),
        Pos(Permissions.CashDrawer.Open, Permissions.Pos.Access),
        Pos(Permissions.CashDrawer.Manage, Permissions.CashDrawer.Open),
        Pos(Permissions.TimeClock.Manage, Permissions.Pos.Access),
        Pos(Permissions.Day.Close, Permissions.Pos.Access),
        Pos(Permissions.Taxes.Exempt, Permissions.Pos.Access),
        Pos(Permissions.GiftCards.Adjust, Permissions.Pos.Access),
        Pos(Permissions.Staff.PinsManage, Permissions.Pos.Access, Permissions.Staff.Read),
    ];

    private static readonly ReadOnlyCollection<PermissionDefinition> _readOnlyAll = Array.AsReadOnly(_all);

    private static readonly FrozenDictionary<string, PermissionDefinition> _byKey =
        _all.ToFrozenDictionary(permission => permission.Key, StringComparer.Ordinal);

    /// <summary>Every permission in catalogue order: back-office and shared ones first, then the reserved POS ones.</summary>
    public static IReadOnlyList<PermissionDefinition> All => _readOnlyAll;

    public static bool Contains(string key) => _byKey.ContainsKey(key);

    public static bool TryGet(string key, [NotNullWhen(true)] out PermissionDefinition? permission) =>
        _byKey.TryGetValue(key, out permission);

    /// <exception cref="KeyNotFoundException">The key isn't in the catalogue.</exception>
    public static PermissionDefinition Get(string key) =>
        _byKey.TryGetValue(key, out var permission)
            ? permission
            : throw new KeyNotFoundException($"'{key}' is not a permission in the catalogue.");

    private static PermissionDefinition BackOffice(string key, params string[] requires) =>
        new(key, PermissionSurface.BackOffice, IsSensitive: false, Array.AsReadOnly(requires));

    private static PermissionDefinition Both(string key, params string[] requires) =>
        new(key, PermissionSurface.Both, IsSensitive: false, Array.AsReadOnly(requires));

    private static PermissionDefinition Pos(string key, params string[] requires) =>
        new(key, PermissionSurface.Pos, IsSensitive: false, Array.AsReadOnly(requires));
}
