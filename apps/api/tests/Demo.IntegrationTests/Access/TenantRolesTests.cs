using Demo.Data;
using Demo.Data.Access;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Access;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Access;

/// <summary>A tenant's roles as the tenant API login sees them, under its query filters and row-level security.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class TenantRolesTests(SqlServerFixture sql) : IAsyncLifetime
{
    private ServiceProvider _api = null!;
    private ServiceProvider _jobs = null!;
    private Guid _tenantA;
    private Guid _tenantB;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _api = sql.CreateServices(TimeProvider.System);
        _jobs = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        _tenantA = await TenantRows.AddPlacedTenantAsync(sql, "roles-a");
        _tenantB = await TenantRows.AddPlacedTenantAsync(sql, "roles-b");
    }

    public async ValueTask DisposeAsync()
    {
        await _api.DisposeAsync();
        await _jobs.DisposeAsync();
    }

    [Fact]
    public async Task Provisioning_creates_the_system_roles_and_the_auditor_role_with_its_permissions()
    {
        await InTenantAsync(_tenantA, db => db.ProvisionRolesAsync(TestContext.Current.CancellationToken));

        var roles = await InTenantAsync(_tenantA, db => db.Roles.OrderBy(role => role.Name).ToListAsync(TestContext.Current.CancellationToken));
        roles.Select(role => (role.Name, role.IsSystem, role.SystemKey)).ShouldBe(
        [
            ("Auditor", false, null),
            ("Manager", true, SystemRoleKeys.Manager),
            ("Owner", true, SystemRoleKeys.Owner),
            ("Reports", true, SystemRoleKeys.Reports),
        ]);
        var stored = await InTenantAsync(_tenantA, db => db.RolePermissions.ToListAsync(TestContext.Current.CancellationToken));
        stored.ShouldAllBe(permission => permission.RoleId == roles[0].Id);
        stored.Select(permission => permission.PermissionKey).ShouldBe(CustomRoleTemplates.Auditor.Permissions, ignoreOrder: true);
    }

    [Fact]
    public async Task Provisioning_twice_changes_nothing_and_does_not_bring_back_a_deleted_auditor()
    {
        await InTenantAsync(_tenantA, db => db.ProvisionRolesAsync(TestContext.Current.CancellationToken));
        await InTenantAsync(_jobs, _tenantA, async db =>
        {
            var auditor = await db.Roles.SingleAsync(role => role.Name == "Auditor", TestContext.Current.CancellationToken);
            await db.RolePermissions.Where(permission => permission.RoleId == auditor.Id).ExecuteDeleteAsync(TestContext.Current.CancellationToken);
            db.Roles.Remove(auditor);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        await InTenantAsync(_tenantA, db => db.ProvisionRolesAsync(TestContext.Current.CancellationToken));

        (await InTenantAsync(_tenantA, db => db.Roles.Select(role => role.Name).ToListAsync(TestContext.Current.CancellationToken)))
            .ShouldBe(["Manager", "Owner", "Reports"], ignoreOrder: true);
    }

    [Fact]
    public async Task Provisioning_adds_a_missing_system_role_without_touching_the_others()
    {
        await InTenantAsync(_tenantA, async db =>
        {
            db.Roles.Add(new Role { Name = "Owner", IsSystem = true, SystemKey = SystemRoleKeys.Owner });
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        await InTenantAsync(_tenantA, db => db.ProvisionRolesAsync(TestContext.Current.CancellationToken));

        (await InTenantAsync(_tenantA, db => db.Roles.Select(role => role.SystemKey).ToListAsync(TestContext.Current.CancellationToken)))
            .ShouldBe([SystemRoleKeys.Owner, SystemRoleKeys.Manager, SystemRoleKeys.Reports], ignoreOrder: true);
    }

    [Fact]
    public async Task Provisioning_one_tenant_leaves_the_other_without_roles()
    {
        await InTenantAsync(_tenantA, db => db.ProvisionRolesAsync(TestContext.Current.CancellationToken));

        (await InTenantAsync(_tenantB, db => db.Roles.CountAsync(TestContext.Current.CancellationToken))).ShouldBe(0);
    }

    [Fact]
    public async Task A_member_is_not_the_last_owner_when_another_active_owner_with_an_account_exists()
    {
        await InTenantAsync(_tenantA, db => db.ProvisionRolesAsync(TestContext.Current.CancellationToken));
        var first = await AddMemberAsync(_tenantA, SystemRoleKeys.Owner);
        await AddMemberAsync(_tenantA, SystemRoleKeys.Owner);

        (await InTenantAsync(_tenantA, db => IsLastOwnerInTransactionAsync(db, first, TestContext.Current.CancellationToken))).ShouldBeFalse();
    }

    [Fact]
    public async Task The_only_owner_is_the_last_one_even_with_managers_archived_owners_and_owners_elsewhere()
    {
        await InTenantAsync(_tenantA, db => db.ProvisionRolesAsync(TestContext.Current.CancellationToken));
        await InTenantAsync(_tenantB, db => db.ProvisionRolesAsync(TestContext.Current.CancellationToken));
        var owner = await AddMemberAsync(_tenantA, SystemRoleKeys.Owner);
        await AddMemberAsync(_tenantA, SystemRoleKeys.Manager);
        await AddMemberAsync(_tenantA, SystemRoleKeys.Owner, archived: true);
        await AddMemberAsync(_tenantA, SystemRoleKeys.Owner, withAccount: false);
        await AddMemberAsync(_tenantB, SystemRoleKeys.Owner);

        (await InTenantAsync(_tenantA, db => IsLastOwnerInTransactionAsync(db, owner, TestContext.Current.CancellationToken))).ShouldBeTrue();
    }

    [Fact]
    public async Task A_member_who_is_not_an_owner_is_never_the_last_owner()
    {
        await InTenantAsync(_tenantA, db => db.ProvisionRolesAsync(TestContext.Current.CancellationToken));
        var manager = await AddMemberAsync(_tenantA, SystemRoleKeys.Manager);

        (await InTenantAsync(_tenantA, db => IsLastOwnerInTransactionAsync(db, manager, TestContext.Current.CancellationToken))).ShouldBeFalse();
    }

    [Fact]
    public async Task The_last_owner_check_refuses_to_run_outside_a_transaction()
    {
        var member = await InTenantAsync(_tenantA, async db =>
        {
            await db.ProvisionRolesAsync(TestContext.Current.CancellationToken);
            return Guid.NewGuid();
        });

        await Should.ThrowAsync<InvalidOperationException>(() =>
            InTenantAsync(_tenantA, db => db.IsLastOwnerAsync(member, TestContext.Current.CancellationToken)));
    }

    [Fact]
    public async Task Two_owners_demoting_each_other_at_once_leave_one_owner()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await InTenantAsync(_tenantA, db => db.ProvisionRolesAsync(cancellationToken));
        var first = await AddMemberAsync(_tenantA, SystemRoleKeys.Owner);
        var second = await AddMemberAsync(_tenantA, SystemRoleKeys.Owner);
        await using var scopeA = _api.CreateAsyncScope();
        await using var scopeB = _api.CreateAsyncScope();
        scopeA.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenantA);
        scopeB.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenantA);
        var dbA = scopeA.ServiceProvider.GetRequiredService<DemoDbContext>();
        var dbB = scopeB.ServiceProvider.GetRequiredService<DemoDbContext>();
        var manager = await dbA.Roles.Where(role => role.SystemKey == SystemRoleKeys.Manager).Select(role => role.Id)
            .SingleAsync(cancellationToken);

        await using var demotingFirst = await dbA.Database.BeginTransactionAsync(cancellationToken);
        (await dbA.IsLastOwnerAsync(first, cancellationToken)).ShouldBeFalse();
        var secondCheck = Task.Run(async () =>
        {
            await using var demotingSecond = await dbB.Database.BeginTransactionAsync(cancellationToken);
            return await dbB.IsLastOwnerAsync(second, cancellationToken);
        }, cancellationToken);
        await Task.Delay(TimeSpan.FromMilliseconds(300), cancellationToken);
        secondCheck.IsCompleted.ShouldBeFalse();
        await dbA.Memberships.Where(membership => membership.Id == first)
            .ExecuteUpdateAsync(setters => setters.SetProperty(membership => membership.RoleId, manager), cancellationToken);
        await demotingFirst.CommitAsync(cancellationToken);

        (await secondCheck).ShouldBeTrue();
    }

    private static async Task<bool> IsLastOwnerInTransactionAsync(DemoDbContext db, Guid membershipId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        return await db.IsLastOwnerAsync(membershipId, cancellationToken);
    }

    private async Task<Guid> AddMemberAsync(Guid tenantId, string systemKey, bool archived = false, bool withAccount = true)
    {
        Guid? userId = null;
        if (withAccount)
        {
            var email = $"member-{Guid.NewGuid():N}@example.test";
            userId = await Auth.SignInRows.AddAccountAsync(sql, email, password: null);
        }

        return await InTenantAsync(tenantId, async db =>
        {
            var role = await db.Roles.SingleAsync(role => role.SystemKey == systemKey, TestContext.Current.CancellationToken);
            var membership = new Membership
            {
                RoleId = role.Id,
                DisplayName = "Member",
                UserId = userId,
                AllStores = true,
                ArchivedAtUtc = archived ? DateTime.UtcNow : null,
            };
            db.Memberships.Add(membership);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            return membership.Id;
        });
    }

    private Task<T> InTenantAsync<T>(Guid tenantId, Func<DemoDbContext, Task<T>> work) => InTenantAsync(_api, tenantId, work);

    private static async Task<T> InTenantAsync<T>(ServiceProvider services, Guid tenantId, Func<DemoDbContext, Task<T>> work)
    {
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        return await work(scope.ServiceProvider.GetRequiredService<DemoDbContext>());
    }

    private Task InTenantAsync(Guid tenantId, Func<DemoDbContext, Task> work) => InTenantAsync(_api, tenantId, work);

    private static async Task InTenantAsync(ServiceProvider services, Guid tenantId, Func<DemoDbContext, Task> work) =>
        await InTenantAsync<int>(services, tenantId, async db =>
        {
            await work(db);
            return 0;
        });
}
