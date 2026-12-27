using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Data;
using Demo.Data.Access;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Access;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Access;

/// <summary>D8.3 (5): <c>/api/backoffice/me</c> gives the signed-in member's effective permissions, stores and a version.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class MeTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Path = "/api/backoffice/me";

    private readonly string _host = $"me-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _otherHost = $"me-other-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private Guid _tenant;
    private Guid _otherTenant;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "me");
        _otherTenant = await TenantRows.AddPlacedTenantAsync(sql, "me-other");
        await TenantRows.AddHostAsync(sql, _tenant, _host);
        await TenantRows.AddHostAsync(sql, _otherTenant, _otherHost);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task The_owner_sees_every_owner_permission_all_stores_and_a_version()
    {
        var (browser, membershipId, _) = await MemberAsync(SystemRoleKeys.Owner);
        using var owned = browser;

        using var response = await browser.GetAsync(Path, TestContext.Current.CancellationToken);
        var me = await ReadAsync(response);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.CacheControl.ShouldNotBeNull().NoStore.ShouldBeTrue();
        me.GetProperty("membershipId").GetGuid().ShouldBe(membershipId);
        me.GetProperty("role").GetProperty("name").GetString().ShouldBe(SystemRoleKeys.Owner);
        // Nobody runs the comparison where there is nothing to compare.
        Permissions(me).ShouldBe(SystemRoles.Owner.Permissions.Except(["performance.run"]).Order(StringComparer.Ordinal));
        me.GetProperty("stores").GetProperty("allStores").GetBoolean().ShouldBeTrue();
        me.GetProperty("stores").GetProperty("storeIds").GetArrayLength().ShouldBe(0);
        me.GetProperty("version").GetString().ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task A_store_scoped_member_sees_their_stores_and_their_roles_keys()
    {
        var (browser, membershipId, _) = await MemberAsync(null, Platform.Access.Permissions.Reports.Read);
        using var owned = browser;
        var storeId = await AddStoreAsync("chicago");
        await InTenantAsync(async db =>
        {
            var membership = await db.Memberships.SingleAsync(row => row.Id == membershipId, TestContext.Current.CancellationToken);
            membership.AllStores = false;
            db.MembershipStores.Add(new MembershipStore { MembershipId = membershipId, StoreId = storeId });
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        var me = await ReadAsync(await browser.GetAsync(Path, TestContext.Current.CancellationToken));

        Permissions(me).ShouldBe(["reports.read"]);
        me.GetProperty("stores").GetProperty("allStores").GetBoolean().ShouldBeFalse();
        me.GetProperty("stores").GetProperty("storeIds").EnumerateArray().Select(id => id.GetGuid()).ShouldBe([storeId]);
    }

    [Fact]
    public async Task Me_names_the_restaurant_and_only_the_members_open_stores()
    {
        var (browser, membershipId, _) = await MemberAsync(null, Platform.Access.Permissions.Reports.Read);
        using var owned = browser;
        var chicago = await AddStoreAsync("chicago");
        var closed = await AddStoreAsync("closed");
        await AddStoreAsync("austin");
        await InTenantAsync(async db =>
        {
            var membership = await db.Memberships.SingleAsync(row => row.Id == membershipId, TestContext.Current.CancellationToken);
            membership.AllStores = false;
            db.MembershipStores.Add(new MembershipStore { MembershipId = membershipId, StoreId = chicago });
            db.MembershipStores.Add(new MembershipStore { MembershipId = membershipId, StoreId = closed });
            (await db.Stores.SingleAsync(store => store.Id == closed, TestContext.Current.CancellationToken)).ArchivedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });
        var name = await InTenantAsync(db => db.Tenants.Where(row => row.Id == _tenant).Select(row => row.Name)
            .SingleAsync(TestContext.Current.CancellationToken));

        var me = await ReadAsync(await browser.GetAsync(Path, TestContext.Current.CancellationToken));

        me.GetProperty("restaurant").GetString().ShouldBe(name);
        me.GetProperty("stores").GetProperty("open").EnumerateArray()
            .Select(store => (store.GetProperty("id").GetGuid(), store.GetProperty("name").GetString()))
            .ShouldBe([(chicago, "chicago")]);
    }

    [Fact]
    public async Task An_owner_gets_every_open_store_by_name()
    {
        var (browser, _, _) = await MemberAsync(SystemRoleKeys.Owner);
        using var owned = browser;
        await AddStoreAsync("chicago");
        await AddStoreAsync("austin");

        var me = await ReadAsync(await browser.GetAsync(Path, TestContext.Current.CancellationToken));

        me.GetProperty("stores").GetProperty("open").EnumerateArray().Select(store => store.GetProperty("name").GetString())
            .ShouldBe(["austin", "chicago"]);
    }

    [Fact]
    public async Task A_demo_session_names_its_persona_and_the_others_and_a_password_session_does_not()
    {
        await AddPersonaAsync("owner", SystemRoleKeys.Owner);
        await AddPersonaAsync("manager", SystemRoleKeys.Manager);
        await using var api = sql.Api.WithWebHostBuilder(builder => builder.UseSetting("Demo:Enabled", "true"));
        using var demo = SignInRows.Browser(api, _host);
        using var signIn = await demo.PostAsync("/api/auth/demo/manager", null, TestContext.Current.CancellationToken);
        signIn.StatusCode.ShouldBe(HttpStatusCode.OK);
        var (real, _, _) = await MemberAsync(SystemRoleKeys.Reports);
        using var owned = real;

        var persona = (await ReadAsync(await demo.GetAsync(Path, TestContext.Current.CancellationToken))).GetProperty("demo");
        var member = await ReadAsync(await real.GetAsync(Path, TestContext.Current.CancellationToken));

        persona.GetProperty("persona").GetString().ShouldBe("manager");
        persona.GetProperty("personas").EnumerateArray()
            .Select(row => (row.GetProperty("key").GetString(), row.GetProperty("role").GetString()))
            .ShouldBe([("manager", SystemRoleKeys.Manager), ("owner", SystemRoleKeys.Owner)]);
        member.GetProperty("demo").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task The_version_stays_while_access_stays_and_changes_when_it_changes()
    {
        var (browser, membershipId, roleId) = await MemberAsync(null, Platform.Access.Permissions.Reports.Read);
        using var owned = browser;
        var first = await VersionAsync(browser);
        var again = await VersionAsync(browser);

        await AddRolePermissionAsync(roleId, Platform.Access.Permissions.Menus.Read);
        await ForgetMemberAsync(membershipId);
        var changed = await VersionAsync(browser);

        again.ShouldBe(first);
        changed.ShouldNotBe(first);
    }

    [Fact]
    public async Task Access_is_cached_until_it_is_forgotten_for_the_tenant()
    {
        var (browser, _, roleId) = await MemberAsync(null, Platform.Access.Permissions.Reports.Read);
        using var owned = browser;
        await VersionAsync(browser);

        await AddRolePermissionAsync(roleId, Platform.Access.Permissions.Menus.Read);
        var cached = Permissions(await ReadAsync(await browser.GetAsync(Path, TestContext.Current.CancellationToken)));
        await sql.Api.Services.GetRequiredService<IMemberAccessCache>().ForgetTenantAsync(_tenant, TestContext.Current.CancellationToken);
        var fresh = Permissions(await ReadAsync(await browser.GetAsync(Path, TestContext.Current.CancellationToken)));

        cached.ShouldBe(["reports.read"]);
        fresh.ShouldBe(["menus.read", "reports.read"]);
    }

    [Fact]
    public async Task Renaming_the_role_changes_the_version()
    {
        var (browser, membershipId, roleId) = await MemberAsync(null, Platform.Access.Permissions.Reports.Read);
        using var owned = browser;
        var first = await VersionAsync(browser);

        await InTenantAsync(async db =>
        {
            var role = await db.Roles.SingleAsync(row => row.Id == roleId, TestContext.Current.CancellationToken);
            role.Name = "Renamed";
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });
        await ForgetMemberAsync(membershipId);

        (await VersionAsync(browser)).ShouldNotBe(first);
    }

    [Fact]
    public async Task A_removed_member_is_signed_out_rather_than_shown_stale_access()
    {
        var (browser, membershipId, _) = await MemberAsync(null, Platform.Access.Permissions.Reports.Read);
        using var owned = browser;
        await VersionAsync(browser);
        var userId = await UserIdAsync(membershipId);

        await InTenantAsync(db => db.Memberships.Where(row => row.Id == membershipId)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.UserId, (Guid?)null), TestContext.Current.CancellationToken));
        await sql.Api.Services.GetRequiredService<IMemberAccessCache>()
            .ForgetMemberAsync(_tenant, userId, TestContext.Current.CancellationToken);

        using var response = await browser.GetAsync(Path, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Me_needs_a_session()
    {
        using var browser = SignInRows.Browser(sql.Api, _host);

        using var response = await browser.GetAsync(Path, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_session_from_another_restaurant_gets_404()
    {
        var email = SignInRows.NewEmail("cookie");
        var userId = await SignInRows.AddAccountAsync(sql, email, _password);
        await SignInRows.AddMemberWithRoleAsync(sql, _tenant, userId, SystemRoleKeys.Owner);
        using var home = SignInRows.Browser(sql.Api, _host);
        using var signIn = await SignInRows.SignInAsync(home, email, _password);
        using var other = SignInRows.Browser(sql.Api, _otherHost);
        using var request = new HttpRequestMessage(HttpMethod.Get, Path);
        request.Headers.Add("Cookie", SignInRows.SessionCookie(signIn));

        using var response = await other.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private async Task<(HttpClient Browser, Guid MembershipId, Guid RoleId)> MemberAsync(string? systemKey, params string[] keys)
    {
        var email = SignInRows.NewEmail("me");
        var userId = await SignInRows.AddAccountAsync(sql, email, _password);
        var membershipId = await SignInRows.AddMemberWithRoleAsync(sql, _tenant, userId, systemKey, keys);
        var roleId = await InTenantAsync(db => db.Memberships.Where(row => row.Id == membershipId).Select(row => row.RoleId)
            .SingleAsync(TestContext.Current.CancellationToken));
        var browser = SignInRows.Browser(sql.Api, _host);
        await SignInRows.SignedInAsync(browser, email, _password);
        return (browser, membershipId, roleId);
    }

    private async Task AddPersonaAsync(string key, string role)
    {
        var userId = await SignInRows.AddAccountAsync(sql, SignInRows.NewEmail(key), null);
        await SignInRows.MakeDemoPersonaAsync(sql, userId);
        var membershipId = await SignInRows.AddMemberWithRoleAsync(sql, _tenant, userId, role);
        await InTenantAsync(async db =>
        {
            (await db.Memberships.SingleAsync(row => row.Id == membershipId, TestContext.Current.CancellationToken)).DemoPersonaKey = key;
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });
    }

    private Task<Guid> UserIdAsync(Guid membershipId) => InTenantAsync(db => db.Memberships.Where(row => row.Id == membershipId)
        .Select(row => row.UserId!.Value).SingleAsync(TestContext.Current.CancellationToken));

    private async Task ForgetMemberAsync(Guid membershipId)
    {
        var userId = await UserIdAsync(membershipId);
        await sql.Api.Services.GetRequiredService<IMemberAccessCache>()
            .ForgetMemberAsync(_tenant, userId, TestContext.Current.CancellationToken);
    }

    private Task AddRolePermissionAsync(Guid roleId, string key) => InTenantAsync(async db =>
    {
        db.RolePermissions.Add(new RolePermission { RoleId = roleId, PermissionKey = key });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    });

    private Task<Guid> AddStoreAsync(string slug) => InTenantAsync(async db =>
    {
        var store = new Store { Slug = slug, Name = slug, TimeZone = "America/Chicago", TaxMarket = Market.US };
        db.Stores.Add(store);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return store.Id;
    });

    private static async Task<string> VersionAsync(HttpClient browser) =>
        (await ReadAsync(await browser.GetAsync(Path, TestContext.Current.CancellationToken))).GetProperty("version").GetString()!;

    private static List<string> Permissions(JsonElement me) =>
        me.GetProperty("permissions").EnumerateArray().Select(key => key.GetString()!).ToList();

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);

    private async Task<T> InTenantAsync<T>(Func<DemoDbContext, Task<T>> work)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);
        return await work(scope.ServiceProvider.GetRequiredService<DemoDbContext>());
    }

    private async Task InTenantAsync(Func<DemoDbContext, Task> work) => await InTenantAsync<int>(async db =>
    {
        await work(db);
        return 0;
    });
}
