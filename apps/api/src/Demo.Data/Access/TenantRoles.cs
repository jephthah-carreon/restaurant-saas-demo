using Demo.Platform.Access;
using Demo.Platform.Identity;
using Microsoft.EntityFrameworkCore;

namespace Demo.Data.Access;

/// <summary>The scope tenant's roles: creating the system roles, and the "always at least one Owner" rule (D1.3d).</summary>
public static class TenantRoles
{
    /// <summary>
    /// Adds the system roles the tenant lacks. A tenant with no roles at all also gets the template roles (the Auditor),
    /// once: a tenant that later deletes one doesn't get it back.
    /// </summary>
    public static async Task ProvisionRolesAsync(this DemoDbContext db, CancellationToken cancellationToken)
    {
        var existing = await db.Roles.IncludeArchived()
            .Select(role => role.SystemKey)
            .ToListAsync(cancellationToken);

        foreach (var definition in SystemRoles.All.Where(definition => !existing.Contains(definition.Key)))
        {
            db.Roles.Add(new Role { Name = definition.Name, IsSystem = true, SystemKey = definition.Key });
        }

        if (existing.Count == 0)
        {
            db.AddOwnRoles(CustomRoleTemplates.All);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Adds roles of the tenant's own, but none whose name it has already, archived ones included.</summary>
    public static async Task AddRolesAsync(this DemoDbContext db, IReadOnlyList<RoleDefinition> templates, CancellationToken cancellationToken)
    {
        var existing = await db.Roles.IncludeArchived().Select(role => role.Name).ToListAsync(cancellationToken);
        db.AddOwnRoles(templates.Where(template => !existing.Contains(template.Name)));
        await db.SaveChangesAsync(cancellationToken);
    }

    private static void AddOwnRoles(this DemoDbContext db, IEnumerable<RoleDefinition> templates)
    {
        foreach (var template in templates)
        {
            var role = new Role { Name = template.Name };
            db.Roles.Add(role);
            db.RolePermissions.AddRange(template.Permissions.Order(StringComparer.Ordinal)
                .Select(key => new RolePermission { RoleId = role.Id, PermissionKey = key }));
        }
    }

    /// <summary>
    /// Whether removing or demoting the member would leave the tenant without an Owner who has joined, or with none but
    /// Owners whom staff have locked. Run it inside the transaction that makes the change: it locks the Owner rows it reads until that
    /// transaction ends, so two Owners demoting each other at once can't both pass. Call it before the transaction's first
    /// audited save: that save takes the tenant's audit chain lock, and taking the row locks after it, in the opposite order
    /// to another request, could deadlock.
    /// </summary>
    /// <exception cref="InvalidOperationException">No transaction is open, so the lock would end with the read.</exception>
    public static async Task<bool> IsLastOwnerAsync(this DemoDbContext db, Guid membershipId, CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Check the last Owner inside the transaction that changes the member.");
        }

        var owners = await db.Database.SqlQuery<OwnerRow>($"""
            SELECT m.Id, CAST(CASE WHEN u.LockoutEnd = {User.StaffLockEnd} THEN 1 ELSE 0 END AS bit) AS IsLocked
            FROM app.Membership AS m WITH (UPDLOCK, HOLDLOCK)
            JOIN app.Role AS r ON r.TenantId = m.TenantId AND r.Id = m.RoleId
            JOIN [identity].[User] AS u ON u.Id = m.UserId
            WHERE m.TenantId = {db.CurrentTenantId} AND r.SystemKey = {SystemRoleKeys.Owner}
              AND m.ArchivedAtUtc IS NULL AND m.UserId IS NOT NULL
            """).ToListAsync(cancellationToken);
        var others = owners.Where(owner => owner.Id != membershipId).ToList();
        return owners.Find(owner => owner.Id == membershipId) is { } member
            && (others.Count == 0 || (!member.IsLocked && others.TrueForAll(owner => owner.IsLocked)));
    }

    private sealed record OwnerRow(Guid Id, bool IsLocked);
}
