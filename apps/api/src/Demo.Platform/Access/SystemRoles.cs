using System.Collections.Frozen;

namespace Demo.Platform.Access;

/// <summary>A role defined in code: a system role, or the template a tenant's own role starts from.</summary>
public sealed record RoleDefinition(string Key, string Name, FrozenSet<string> Permissions);

/// <summary>
/// The system roles every tenant has (D8.1). They take their permissions from here, never from stored rows (D8.3 (3)),
/// so a new permission reaches the Owner as soon as it is in the catalogue.
/// </summary>
public static class SystemRoles
{
    public static RoleDefinition Owner { get; } = new(
        SystemRoleKeys.Owner,
        "Owner",
        PermissionCatalogue.All.Where(permission => permission.Surface != PermissionSurface.Pos)
            .Select(permission => permission.Key)
            .ToFrozenSet(StringComparer.Ordinal));

    public static RoleDefinition Manager { get; } = new(
        SystemRoleKeys.Manager,
        "Manager",
        Set(
            Permissions.Orders.Read,
            Permissions.Orders.Manage,
            Permissions.Orders.Discount,
            Permissions.Orders.Refund,
            Permissions.Menus.Read,
            Permissions.Menus.Write,
            Permissions.Stores.Read,
            Permissions.Stores.HoursWrite,
            Permissions.Stores.TablesWrite,
            Permissions.Devices.Manage,
            Permissions.Discounts.Manage,
            Permissions.Reports.Read,
            Permissions.Staff.Read,
            Permissions.Staff.Write,
            Permissions.Settings.Read,
            Permissions.Customers.Read));

    public static RoleDefinition Reports { get; } = new(
        SystemRoleKeys.Reports,
        "Reports",
        Set(Permissions.Reports.Read, Permissions.Menus.Read, Permissions.Stores.Read));

    public static IReadOnlyList<RoleDefinition> All { get; } = Array.AsReadOnly([Owner, Manager, Reports]);

    public static RoleDefinition? Find(string? key) => All.FirstOrDefault(role => role.Key == key);

    internal static FrozenSet<string> Set(params string[] keys) => keys.ToFrozenSet(StringComparer.Ordinal);
}

/// <summary>Roles a new tenant gets as its own (custom) roles: stored like any role the tenant makes, and editable.</summary>
public static class CustomRoleTemplates
{
    public static RoleDefinition Auditor { get; } = new(
        "auditor",
        "Auditor",
        SystemRoles.Set(Permissions.Audit.Read, Permissions.Reports.Read, Permissions.Orders.Read));

    /// <summary>Reads the reports and compares how fast they can be read (D13.1 (5)). Only for a restaurant that asks for it.</summary>
    public static RoleDefinition Analyst { get; } = new(
        "analyst",
        "Analyst",
        SystemRoles.Set(Permissions.Reports.Read, Permissions.Performance.Run));

    /// <summary>What every new tenant gets.</summary>
    public static IReadOnlyList<RoleDefinition> All { get; } = Array.AsReadOnly([Auditor]);
}

/// <summary>What a role grants.</summary>
public static class RolePermissions
{
    /// <summary>
    /// A system role's set from code; a tenant's own role's stored keys, without keys the catalogue no longer has or
    /// reserved POS keys. A custom role never gains a permission it didn't store (D8.3 (3)).
    /// </summary>
    /// <param name="systemKey">The system role's key; <see langword="null"/> for a role of the tenant's own.</param>
    /// <param name="storedKeys">The keys stored with a role of the tenant's own.</param>
    /// <param name="hasPerformancePage">Whether the restaurant has that page. In all others nobody holds its permission (D13.1).</param>
    public static FrozenSet<string> Effective(string? systemKey, IEnumerable<string> storedKeys, bool hasPerformancePage)
    {
        IEnumerable<string> keys = systemKey is not null
            ? SystemRoles.Find(systemKey)?.Permissions ?? FrozenSet<string>.Empty
            : storedKeys.Where(key => PermissionCatalogue.TryGet(key, out var permission) && permission.Surface != PermissionSurface.Pos);
        return keys.Where(key => hasPerformancePage || key != Permissions.Performance.Run).ToFrozenSet(StringComparer.Ordinal);
    }
}
