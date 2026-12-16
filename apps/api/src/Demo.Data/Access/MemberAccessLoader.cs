using Demo.Platform.Access;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Demo.Data.Access;

public static partial class MemberAccessLoader
{
    /// <summary>
    /// The account's active membership in the scope tenant with its effective permissions and stores, or
    /// <see langword="null"/> when it has none. Three key seeks: the membership with its role, the role's stored keys
    /// (custom roles only) and the member's stores (store-scoped members only). Stored keys the role no longer grants (removed from the catalogue, or
    /// reserved) are ignored and logged, D8.3 (3).
    /// </summary>
    public static async Task<MemberAccess?> LoadMemberAccessAsync(
        this DemoDbContext db, Guid userId, ILogger logger, CancellationToken cancellationToken)
    {
        var member = await db.Memberships
            .Where(membership => membership.UserId == userId)
            .Join(db.Roles, membership => membership.RoleId, role => role.Id, (membership, role) => new
            {
                membership.Id,
                membership.RoleId,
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
        var stores = member.AllStores
            ? StoreScope.All
            : await StoreListAsync(db, member.Id, cancellationToken);
        var permissions = RolePermissions.Effective(member.SystemKey, storedKeys);
        var ignored = storedKeys.Where(key => !permissions.Contains(key)).ToList();
        if (ignored.Count > 0)
        {
            LogIgnoredKeys(logger, member.RoleId, string.Join(", ", ignored));
        }

        return new MemberAccess(member.Id, member.RoleId, permissions, stores);
    }

    private static async Task<StoreScope> StoreListAsync(DemoDbContext db, Guid membershipId, CancellationToken cancellationToken)
    {
        var storeIds = await db.MembershipStores.Where(link => link.MembershipId == membershipId)
            .Select(link => link.StoreId)
            .ToListAsync(cancellationToken);
        return storeIds.Count == 0 ? StoreScope.None : StoreScope.Only(storeIds);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Role {RoleId} stores permission keys it no longer grants: {Keys}")]
    private static partial void LogIgnoredKeys(ILogger logger, Guid roleId, string keys);
}
