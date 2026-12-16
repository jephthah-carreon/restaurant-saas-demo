using System.Collections.Frozen;
using System.Security.Cryptography;
using System.Text;

namespace Demo.Platform.Access;

/// <summary>What a signed-in member may do in the scope tenant: their effective permissions and their stores.</summary>
public sealed record MemberAccess(
    Guid MembershipId,
    string DisplayName,
    Guid RoleId,
    string RoleName,
    FrozenSet<string> Permissions,
    StoreScope Stores)
{
    /// <summary>
    /// Changes exactly when the role (or its name), the permissions or the stores change, so the back office can tell
    /// its copy is stale (D8.3 (5)). Worked out on each read, so a copy made with <c>with</c> gets its own.
    /// </summary>
    public string Version => VersionOf(RoleId, RoleName, Permissions, Stores);

    public bool Has(string permission) => Permissions.Contains(permission);

    public Grantor AsGrantor() => new(MembershipId, Permissions, Stores);

    private static string VersionOf(Guid roleId, string roleName, FrozenSet<string> permissions, StoreScope stores)
    {
        var text = new StringBuilder()
            .Append(roleId.ToString("N")).Append('|')
            .Append(roleName).Append('|')
            .AppendJoin(',', permissions.Order(StringComparer.Ordinal)).Append('|')
            .Append(stores.AllStores ? "*" : string.Join(',', stores.StoreIds.Order()));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())))[..16];
    }
}
