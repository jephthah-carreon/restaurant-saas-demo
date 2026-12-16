using System.Collections.Frozen;

namespace Demo.Platform.Access;

/// <summary>The stores a member works in: all of them, or a list.</summary>
public sealed class StoreScope
{
    private StoreScope(bool allStores, FrozenSet<Guid> storeIds)
    {
        AllStores = allStores;
        StoreIds = storeIds;
    }

    public static StoreScope All { get; } = new(allStores: true, FrozenSet<Guid>.Empty);

    /// <summary>A store-scoped member whose stores have all been taken away: they see no store data.</summary>
    public static StoreScope None { get; } = new(allStores: false, FrozenSet<Guid>.Empty);

    public bool AllStores { get; }

    /// <summary>The stores, when <see cref="AllStores"/> is false.</summary>
    public FrozenSet<Guid> StoreIds { get; }

    /// <exception cref="ArgumentException">No stores: a member works in at least one.</exception>
    public static StoreScope Only(params IEnumerable<Guid> storeIds)
    {
        var stores = storeIds.ToFrozenSet();
        return stores.Count > 0
            ? new StoreScope(allStores: false, stores)
            : throw new ArgumentException("A store scope lists at least one store.", nameof(storeIds));
    }

    /// <summary>Whether every store in <paramref name="other"/> is one of these stores.</summary>
    public bool Covers(StoreScope other) => AllStores || (!other.AllStores && other.StoreIds.IsSubsetOf(StoreIds));
}

/// <summary>The member making a change: who they are, what they hold and where they work.</summary>
public sealed record Grantor(Guid MembershipId, FrozenSet<string> Permissions, StoreScope Stores);

public enum GrantOutcome
{
    Allowed,

    /// <summary>A member may not change their own role or stores.</summary>
    SelfChange,

    /// <summary>The change gives or touches permissions the grantor doesn't hold; <see cref="GrantCheck.Missing"/> lists them.</summary>
    ExceedsPermissions,

    /// <summary>The change gives or touches stores outside the grantor's stores.</summary>
    ExceedsStores,

    /// <summary>Roles are tenant-wide, so only a member who works in every store changes them (D6.4).</summary>
    NeedsAllStores,

    UnknownPermission,

    /// <summary>Reserved POS permissions are in no role until the POS is built (D8.1).</summary>
    ReservedPermission,

    /// <summary>A permission in the role needs another the role lacks; <see cref="GrantCheck.Missing"/> lists them.</summary>
    MissingRequirement,
}

/// <summary>The result of a grant check, with the keys that caused a refusal.</summary>
public sealed record GrantCheck(GrantOutcome Outcome, IReadOnlyList<string> Missing)
{
    public static GrantCheck Allowed { get; } = new(GrantOutcome.Allowed, []);

    public bool IsAllowed => Outcome == GrantOutcome.Allowed;
}

/// <summary>
/// The strict grant ceiling (D1.3d, D6.4): you give only what you hold, to members whose permissions and stores are
/// all within yours, and never to yourself. The last-Owner rule needs the database and is checked where members change.
/// </summary>
public static class GrantCeiling
{
    /// <summary>
    /// Whether the grantor may create a role (no <paramref name="currentKeys"/>) or edit one so that it holds
    /// <paramref name="keys"/>. The grantor must hold the role's current permissions too, so nobody reshapes a role
    /// above them. System roles take their sets from code: the caller refuses to edit them before asking this.
    /// </summary>
    public static GrantCheck CheckRoleEdit(Grantor grantor, IEnumerable<string> currentKeys, IEnumerable<string> keys)
    {
        var wanted = keys.Distinct(StringComparer.Ordinal).ToList();
        if (!grantor.Stores.AllStores)
        {
            return new GrantCheck(GrantOutcome.NeedsAllStores, []);
        }

        var unknown = wanted.Where(key => !PermissionCatalogue.Contains(key)).ToList();
        if (unknown.Count > 0)
        {
            return new GrantCheck(GrantOutcome.UnknownPermission, unknown);
        }

        var reserved = wanted.Where(key => PermissionCatalogue.Get(key).Surface == PermissionSurface.Pos).ToList();
        if (reserved.Count > 0)
        {
            return new GrantCheck(GrantOutcome.ReservedPermission, reserved);
        }

        var missingRequirements = wanted.SelectMany(key => PermissionCatalogue.Get(key).Requires)
            .Where(required => !wanted.Contains(required, StringComparer.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (missingRequirements.Count > 0)
        {
            return new GrantCheck(GrantOutcome.MissingRequirement, missingRequirements);
        }

        return WithinPermissions(grantor, currentKeys.Where(PermissionCatalogue.Contains).Concat(wanted));
    }

    /// <summary>Whether the grantor may give a member a role holding <paramref name="rolePermissions"/>, in <paramref name="stores"/>.</summary>
    public static GrantCheck CheckAssign(Grantor grantor, Guid membershipId, IEnumerable<string> rolePermissions, StoreScope stores) =>
        WithinReach(grantor, membershipId, rolePermissions, stores);

    /// <summary>
    /// Whether the grantor may move a member from their current role and stores to new ones: the grantor must reach
    /// the member as they are and the member as they would be.
    /// </summary>
    public static GrantCheck CheckReassign(
        Grantor grantor,
        Guid membershipId,
        IEnumerable<string> currentRolePermissions,
        StoreScope currentStores,
        IEnumerable<string> newRolePermissions,
        StoreScope newStores)
    {
        var current = CheckEditMember(grantor, membershipId, currentRolePermissions, currentStores);
        return current.IsAllowed ? CheckAssign(grantor, membershipId, newRolePermissions, newStores) : current;
    }

    /// <summary>Whether the grantor may edit or archive a member with their current role and stores.</summary>
    public static GrantCheck CheckEditMember(
        Grantor grantor, Guid membershipId, IEnumerable<string> currentRolePermissions, StoreScope currentStores) =>
        WithinReach(grantor, membershipId, currentRolePermissions, currentStores);

    private static GrantCheck WithinReach(Grantor grantor, Guid membershipId, IEnumerable<string> permissions, StoreScope stores)
    {
        if (membershipId == grantor.MembershipId)
        {
            return new GrantCheck(GrantOutcome.SelfChange, []);
        }

        var check = WithinPermissions(grantor, permissions);
        if (!check.IsAllowed)
        {
            return check;
        }

        return grantor.Stores.Covers(stores) ? GrantCheck.Allowed : new GrantCheck(GrantOutcome.ExceedsStores, []);
    }

    private static GrantCheck WithinPermissions(Grantor grantor, IEnumerable<string> permissions)
    {
        var missing = permissions.Where(key => !grantor.Permissions.Contains(key)).Distinct(StringComparer.Ordinal).ToList();
        return missing.Count == 0 ? GrantCheck.Allowed : new GrantCheck(GrantOutcome.ExceedsPermissions, missing);
    }
}
