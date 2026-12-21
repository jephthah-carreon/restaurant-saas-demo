using System.Collections.Frozen;

namespace Demo.Platform.Access;

/// <summary>
/// The fixed "Platform Support" set a support session works with (D1.2k). It is in code only, so it is never a role a
/// tenant can see, give or change: every back-office and shared permission except the sensitive ones (refunds, payment
/// settings, the audit log, performance runs) and the two that change who holds which role.
/// </summary>
public static class SupportAccess
{
    public const string RoleName = "Platform Support";

    private static readonly FrozenSet<string> _offLimits = new[] { Permissions.Roles.Write, Permissions.Staff.Write }
        .ToFrozenSet(StringComparer.Ordinal);

    public static FrozenSet<string> Granted { get; } = PermissionCatalogue.All
        .Where(permission => permission.Surface != PermissionSurface.Pos && !permission.IsSensitive && !_offLimits.Contains(permission.Key))
        .Select(permission => permission.Key)
        .ToFrozenSet(StringComparer.Ordinal);
}
