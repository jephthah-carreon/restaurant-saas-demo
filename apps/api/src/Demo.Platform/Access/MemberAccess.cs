using System.Collections.Frozen;

namespace Demo.Platform.Access;

/// <summary>What a signed-in member may do in the scope tenant: their effective permissions and their stores.</summary>
public sealed record MemberAccess(Guid MembershipId, Guid RoleId, FrozenSet<string> Permissions, StoreScope Stores)
{
    public bool Has(string permission) => Permissions.Contains(permission);

    public Grantor AsGrantor() => new(MembershipId, Permissions, Stores);
}
