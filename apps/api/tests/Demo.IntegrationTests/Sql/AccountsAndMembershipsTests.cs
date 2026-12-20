using Demo.Data;
using Demo.Platform.Access;
using Demo.Platform.Identity;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Sql;

/// <summary>
/// Global accounts on Identity's user store, and the tenant-owned memberships, roles and links under them. Rows are
/// written as the jobs login, which row-level security lets through, so the keys are what refuse a link across tenants.
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class AccountsAndMembershipsTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const int ForeignKeyViolation = 547;
    private const int DuplicateKey = 2601;

    private static readonly DateTime _archivedAt = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    private ServiceProvider _jobs = null!;
    private ServiceProvider _tenantApi = null!;
    private Guid _tenantA;
    private Guid _tenantB;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _jobs = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        _tenantApi = sql.CreateServices(TimeProvider.System, services => services
            .AddLogging()
            .AddIdentityCore<User>()
            .AddEntityFrameworkStores<DemoDbContext>());
        _tenantA = await TenantRows.AddPlacedTenantAsync(sql, "accounts-a");
        _tenantB = await TenantRows.AddPlacedTenantAsync(sql, "accounts-b");
    }

    public async ValueTask DisposeAsync()
    {
        await _jobs.DisposeAsync();
        await _tenantApi.DisposeAsync();
    }

    [Fact]
    public async Task Accounts_are_in_the_identity_schema_outside_tenancy_and_row_level_security()
    {
        await using var connection = await sql.OpenAsync();

        (await ScalarAsync<string>(connection, """
            SELECT STRING_AGG(name, ',') WITHIN GROUP (ORDER BY name) FROM sys.tables WHERE SCHEMA_NAME(schema_id) = N'identity'
            """)).ShouldBe("User,UserClaim,UserLogin,UserPasskey,UserToken");
        (await ScalarAsync<int>(connection, """
            SELECT COUNT(*) FROM sys.columns AS c JOIN sys.tables AS t ON t.object_id = c.object_id
            WHERE SCHEMA_NAME(t.schema_id) = N'identity' AND c.name = N'TenantId'
            """)).ShouldBe(0);
        (await ScalarAsync<int>(connection, """
            SELECT COUNT(*) FROM sys.security_predicates WHERE OBJECT_SCHEMA_NAME(target_object_id) = N'identity'
            """)).ShouldBe(0);
    }

    [Fact]
    public async Task The_access_tables_are_under_row_level_security()
    {
        await using var connection = await sql.OpenAsync();

        (await ScalarAsync<string>(connection, """
            SELECT STRING_AGG(CONCAT(OBJECT_NAME(target_object_id), ':', predicates), ',') WITHIN GROUP (ORDER BY OBJECT_NAME(target_object_id))
            FROM (SELECT target_object_id, COUNT(*) AS predicates FROM sys.security_predicates
                  WHERE OBJECT_NAME(target_object_id) IN (N'Membership', N'MembershipStore', N'Role', N'RolePermission')
                  GROUP BY target_object_id) AS covered
            """)).ShouldBe("Membership:3,MembershipStore:3,Role:3,RolePermission:3");
    }

    [Fact]
    public async Task Identitys_store_creates_an_account_and_finds_it_by_email_as_the_tenant_api_login()
    {
        var user = new User { UserName = "mia@example.test", Email = "mia@example.test" };

        await WithUsersAsync(async users => (await users.CreateAsync(user)).Succeeded.ShouldBeTrue());
        var found = await WithUsersAsync(users => users.FindByEmailAsync("MIA@example.test"));

        found.ShouldNotBeNull();
        found.Id.ShouldBe(user.Id);
        found.Id.ShouldNotBe(Guid.Empty);
    }

    [Fact]
    public async Task A_second_account_with_the_same_email_is_refused()
    {
        await WithUsersAsync(async users =>
            (await users.CreateAsync(new User { UserName = "first", Email = "same@example.test" })).Succeeded.ShouldBeTrue());

        var thrown = await Should.ThrowAsync<DbUpdateException>(() => WithUsersAsync(users =>
            users.CreateAsync(new User { UserName = "second", Email = "SAME@example.test" })));

        Number(thrown).ShouldBe(DuplicateKey);
    }

    [Fact]
    public async Task A_tenant_sees_only_its_own_roles_memberships_and_links_through_the_tenant_api_login()
    {
        var userId = await AddUserAsync("both@example.test");
        foreach (var (tenant, name) in new[] { (_tenantA, "A"), (_tenantB, "B") })
        {
            var roleId = await AddRoleAsync(tenant, $"Manager {name}", "manage-menu");
            var storeId = await AddStoreAsync(tenant, $"{name.ToLowerInvariant()}-main");
            var membershipId = await AddMembershipAsync(tenant, roleId, $"Member {name}", userId);
            await AddStoreLinkAsync(tenant, membershipId, storeId);
        }

        var seen = await AsTenantApiAsync(_tenantA, async db => new[]
        {
            string.Join(',', await db.Roles.Select(role => role.Name).ToListAsync(TestContext.Current.CancellationToken)),
            string.Join(',', await db.Memberships.Select(member => member.DisplayName).ToListAsync(TestContext.Current.CancellationToken)),
            (await db.MembershipStores.CountAsync(TestContext.Current.CancellationToken)).ToString(System.Globalization.CultureInfo.InvariantCulture),
            (await db.RolePermissions.CountAsync(TestContext.Current.CancellationToken)).ToString(System.Globalization.CultureInfo.InvariantCulture),
            await db.Database.SqlQuery<string>($"""
                SELECT CONCAT((SELECT COUNT(*) FROM app.Role), ',', (SELECT COUNT(*) FROM app.RolePermission), ',',
                    (SELECT COUNT(*) FROM app.Membership), ',', (SELECT COUNT(*) FROM app.MembershipStore)) AS [Value]
                """).SingleAsync(TestContext.Current.CancellationToken),
        });

        seen.ShouldBe(["Manager A", "Member A", "1", "1", "1,1,1,1"]);
    }

    [Fact]
    public async Task A_membership_cannot_take_another_tenants_role()
    {
        var roleB = await AddRoleAsync(_tenantB, "Manager B");

        var thrown = await Should.ThrowAsync<DbUpdateException>(() => AddMembershipAsync(_tenantA, roleB, "Member A"));

        Number(thrown).ShouldBe(ForeignKeyViolation);
    }

    [Fact]
    public async Task A_store_link_cannot_reach_another_tenants_store_or_membership()
    {
        var roleA = await AddRoleAsync(_tenantA, "Manager A");
        var roleB = await AddRoleAsync(_tenantB, "Manager B");
        var membershipA = await AddMembershipAsync(_tenantA, roleA, "Member A");
        var membershipB = await AddMembershipAsync(_tenantB, roleB, "Member B");
        var storeA = await AddStoreAsync(_tenantA, "a-main");
        var storeB = await AddStoreAsync(_tenantB, "b-main");

        Number(await Should.ThrowAsync<DbUpdateException>(() => AddStoreLinkAsync(_tenantA, membershipA, storeB)))
            .ShouldBe(ForeignKeyViolation);
        Number(await Should.ThrowAsync<DbUpdateException>(() => AddStoreLinkAsync(_tenantA, membershipB, storeA)))
            .ShouldBe(ForeignKeyViolation);
    }

    [Fact]
    public async Task A_role_permission_cannot_reach_another_tenants_role()
    {
        var roleB = await AddRoleAsync(_tenantB, "Manager B");

        var thrown = await Should.ThrowAsync<DbUpdateException>(() => InTenantAsync(_tenantA, db =>
        {
            db.RolePermissions.Add(new RolePermission { RoleId = roleB, PermissionKey = "manage-menu" });
            return db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }));

        Number(thrown).ShouldBe(ForeignKeyViolation);
    }

    [Fact]
    public async Task An_account_has_one_membership_per_tenant_and_may_join_other_tenants()
    {
        var userId = await AddUserAsync("one@example.test");
        var roleA = await AddRoleAsync(_tenantA, "Manager A");
        var roleB = await AddRoleAsync(_tenantB, "Manager B");
        await AddMembershipAsync(_tenantA, roleA, "First", userId);

        await AddMembershipAsync(_tenantB, roleB, "Elsewhere", userId);
        var thrown = await Should.ThrowAsync<DbUpdateException>(() => AddMembershipAsync(_tenantA, roleA, "Second", userId));

        Number(thrown).ShouldBe(DuplicateKey);
    }

    [Fact]
    public async Task Members_without_an_account_can_be_many()
    {
        var roleA = await AddRoleAsync(_tenantA, "Cashier");

        await AddMembershipAsync(_tenantA, roleA, "Till one");
        await AddMembershipAsync(_tenantA, roleA, "Till two");

        (await InTenantAsync(_tenantA, db => db.Memberships.CountAsync(TestContext.Current.CancellationToken))).ShouldBe(2);
    }

    [Fact]
    public async Task A_removed_member_is_archived_hidden_by_default_and_keeps_their_row_and_store_links()
    {
        var userId = await AddUserAsync("gone@example.test");
        var roleA = await AddRoleAsync(_tenantA, "Manager A");
        var storeA = await AddStoreAsync(_tenantA, "a-main");
        var membershipId = await AddMembershipAsync(_tenantA, roleA, "Leaving", userId);
        await AddStoreLinkAsync(_tenantA, membershipId, storeA);

        await InTenantAsync(_tenantA, async db =>
        {
            var member = await db.Memberships.SingleAsync(TestContext.Current.CancellationToken);
            member.ArchivedAtUtc = _archivedAt;
            return await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        (await InTenantAsync(_tenantA, db => db.Memberships.CountAsync(TestContext.Current.CancellationToken))).ShouldBe(0);
        (await InTenantAsync(_tenantA, db => db.Memberships.IncludeArchived().Select(member => member.DisplayName)
            .SingleAsync(TestContext.Current.CancellationToken))).ShouldBe("Leaving");
        (await InTenantAsync(_tenantA, db => db.MembershipStores.CountAsync(TestContext.Current.CancellationToken))).ShouldBe(1);
        Number(await Should.ThrowAsync<DbUpdateException>(() => AddMembershipAsync(_tenantA, roleA, "Back again", userId)))
            .ShouldBe(DuplicateKey);
    }

    private static int Number(DbUpdateException thrown) => thrown.InnerException.ShouldBeOfType<SqlException>().Number;

    private async Task<Guid> AddUserAsync(string email)
    {
        var user = new User { UserName = email, Email = email };
        await WithUsersAsync(async users => (await users.CreateAsync(user)).Succeeded.ShouldBeTrue());
        return user.Id;
    }

    private Task<Guid> AddRoleAsync(Guid tenantId, string name, params string[] permissions) => InTenantAsync(tenantId, async db =>
    {
        var role = new Role { Name = name };
        db.Roles.Add(role);
        db.RolePermissions.AddRange(permissions.Select(key => new RolePermission { RoleId = role.Id, PermissionKey = key }));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return role.Id;
    });

    private Task<Guid> AddStoreAsync(Guid tenantId, string slug) => InTenantAsync(tenantId, async db =>
    {
        var store = new Store { Slug = slug, Name = $"Store {slug}", TimeZone = "America/New_York", TaxMarket = Market.US };
        db.Stores.Add(store);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return store.Id;
    });

    private Task<Guid> AddMembershipAsync(Guid tenantId, Guid roleId, string displayName, Guid? userId = null) =>
        InTenantAsync(tenantId, async db =>
        {
            var membership = new Membership { RoleId = roleId, DisplayName = displayName, UserId = userId };
            db.Memberships.Add(membership);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            return membership.Id;
        });

    private Task<int> AddStoreLinkAsync(Guid tenantId, Guid membershipId, Guid storeId) => InTenantAsync(tenantId, db =>
    {
        db.MembershipStores.Add(new MembershipStore { MembershipId = membershipId, StoreId = storeId });
        return db.SaveChangesAsync(TestContext.Current.CancellationToken);
    });

    private async Task<T> WithUsersAsync<T>(Func<UserManager<User>, Task<T>> work)
    {
        await using var scope = _tenantApi.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<UserManager<User>>());
    }

    private async Task WithUsersAsync(Func<UserManager<User>, Task> work)
    {
        await using var scope = _tenantApi.CreateAsyncScope();
        await work(scope.ServiceProvider.GetRequiredService<UserManager<User>>());
    }

    private Task<T> InTenantAsync<T>(Guid tenantId, Func<DemoDbContext, Task<T>> work) => InScopeAsync(_jobs, tenantId, work);

    private Task<T> AsTenantApiAsync<T>(Guid tenantId, Func<DemoDbContext, Task<T>> work) => InScopeAsync(_tenantApi, tenantId, work);

    private static async Task<T> InScopeAsync<T>(ServiceProvider services, Guid tenantId, Func<DemoDbContext, Task<T>> work)
    {
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        return await work(scope.ServiceProvider.GetRequiredService<DemoDbContext>());
    }

    private static async Task<T> ScalarAsync<T>(SqlConnection connection, string sql)
    {
        await using var command = new SqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }
}
