using System.Collections.Frozen;

namespace Demo.Platform.Access;

/// <summary>
/// The fixed "Platform Support" set a support session works with (D1.2k). It is in code only, so it is never a role a
/// tenant can see, give or change: every back-office and shared permission except the sensitive ones (refunds, payment
/// settings, the audit log, performance runs) and the two that change who holds which role. Erasing a customer is sensitive
/// and in it all the same: people ask the platform for that too (D9.5 (4)).
/// </summary>
public static class SupportAccess
{
    public const string RoleName = "Platform Support";

    private static readonly FrozenSet<string> _offLimits = new[] { Permissions.Roles.Write, Permissions.Staff.Write }
        .ToFrozenSet(StringComparer.Ordinal);

    public static FrozenSet<string> Granted { get; } = PermissionCatalogue.All
        .Where(permission => permission.Surface != PermissionSurface.Pos && (!permission.IsSensitive || permission.Key == Permissions.Customers.Erase) && !_offLimits.Contains(permission.Key))
        .Select(permission => permission.Key)
        .ToFrozenSet(StringComparer.Ordinal);
}
