using System.Collections.Frozen;
using Demo.Platform.Access;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Demo.Data.Access;

/// <summary>A member's access as stored: what the cache keeps, before the role's permissions are worked out in code.</summary>
public sealed record StoredMemberAccess(
    Guid MembershipId,
    string DisplayName,
    Guid RoleId,
    string RoleName,
    string? SystemKey,
    IReadOnlyList<string> StoredKeys,
    bool AllStores,
    IReadOnlyList<Guid> StoreIds)
{
    /// <summary>Whether the restaurant has the performance page, which only the one with a million orders does (D13.1).</summary>
    public bool HasPerformancePage { get; init; }
}

public static partial class MemberAccessLoader
{
    /// <summary>
    /// The account's active membership in the scope tenant, as stored, or <see langword="null"/> when it has none. Three
    /// key seeks: the membership with its role, the role's stored keys (custom roles only) and the member's stores
    /// (store-scoped members only).
    /// </summary>
    public static async Task<StoredMemberAccess?> LoadStoredMemberAccessAsync(
        this DemoDbContext db, Guid userId, CancellationToken cancellationToken)
    {
        var member = await db.Memberships
            .Where(membership => membership.UserId == userId)
            .Join(db.Roles, membership => membership.RoleId, role => role.Id, (membership, role) => new
            {
                membership.Id,
                membership.DisplayName,
                membership.RoleId,
                RoleName = role.Name,
                membership.AllStores,
                role.SystemKey,
            })
            .AsNoTracking()
            .SingleOrDefaultAsync(cancellationToken);
        if (member is null)
        {
            return null;
        }

        var storedKeys = member.SystemKey is null
            ? await db.RolePermissions.Where(permission => permission.RoleId == member.RoleId)
                .Select(permission => permission.PermissionKey)
                .ToListAsync(cancellationToken)
            : [];
        var storeIds = member.AllStores
            ? []
            : await db.MembershipStores.Where(link => link.MembershipId == member.Id)
                .Select(link => link.StoreId)
                .ToListAsync(cancellationToken);
        return new StoredMemberAccess(
            member.Id, member.DisplayName, member.RoleId, member.RoleName, member.SystemKey, storedKeys, member.AllStores, storeIds);
    }

    /// <summary>
    /// The member's effective access: a system role's permissions from code, a custom role's stored keys the catalogue
    /// still grants. Stored keys it no longer grants (removed, or reserved) are ignored, D8.3 (3). Nobody has the performance
    /// page's permission in a restaurant without that page.
    /// </summary>
    public static MemberAccess ToMemberAccess(this StoredMemberAccess stored)
    {
        var permissions = RolePermissions.Effective(stored.SystemKey, stored.StoredKeys);
        if (!stored.HasPerformancePage)
        {
            permissions = permissions.Where(key => key != Permissions.Performance.Run).ToFrozenSet(StringComparer.Ordinal);
        }

        var stores = stored.AllStores ? StoreScope.All
            : stored.StoreIds.Count == 0 ? StoreScope.None
            : StoreScope.Only(stored.StoreIds);
        return new MemberAccess(stored.MembershipId, stored.DisplayName, stored.RoleId, stored.RoleName, permissions, stores);
    }

    /// <summary>Logs the stored keys the role no longer grants, once per load rather than on every request.</summary>
    public static void ReportIgnoredKeys(this StoredMemberAccess stored, ILogger logger)
    {
        var permissions = RolePermissions.Effective(stored.SystemKey, stored.StoredKeys);
        var ignored = stored.StoredKeys.Where(key => !permissions.Contains(key)).ToList();
        if (ignored.Count > 0)
        {
            LogIgnoredKeys(logger, stored.RoleId, string.Join(", ", ignored));
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Role {RoleId} stores permission keys it no longer grants: {Keys}")]
    private static partial void LogIgnoredKeys(ILogger logger, Guid roleId, string keys);
}
