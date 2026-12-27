using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Data;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.PlatformAuth;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Access;
using Demo.Platform.Audit;
using Demo.Platform.Errors;
using Demo.Platform.Identity;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.Audit;

/// <summary>The restaurant's and the platform's views of the audit log (D1.2l), and verifying the chains now (D5.3).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class AuditLogViewTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string TenantAudit = "/api/backoffice/audit";
    private const string PlatformAudit = "/api/platform/audit";

    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow.AddTicks(-(DateTimeOffset.UtcNow.Ticks % TimeSpan.TicksPerMinute)));
    private readonly string _password = SignInRows.NewPassword();
    private readonly string _host = $"audit-{Guid.NewGuid():N}.demo.localhost";
    private WebApplicationFactory<Program> _api = null!;
    private Guid _tenant;
    private Guid _other;
    private HttpClient _admin = null!;
    private Guid _adminId;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _api = sql.Api.WithWebHostBuilder(builder => builder
            .UseSetting("Demo:Enabled", "true")
            .ConfigureTestServices(services => services.AddSingleton<TimeProvider>(_time)));
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "audit-view");
        _other = await TenantRows.AddPlacedTenantAsync(sql, "audit-other");
        await TenantRows.AddHostAsync(sql, _tenant, _host);

        var email = SignInRows.NewEmail("avery");
        _adminId = await PlatformRows.AddStaffAsync(sql, email, _password);
        var (key, _) = await PlatformRows.AddMfaAsync(sql, _adminId);
        _admin = PlatformRows.Browser(_api);
        await PlatformRows.SignedInAsync(_admin, email, _password, SignInRows.CodeFor(key, _time.GetUtcNow()));
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _api.DisposeAsync();
    }

    [Fact]
    public async Task The_owner_sees_their_restaurants_entries_with_support_reasons_and_no_client_details()
    {
        var session = Guid.NewGuid();
        await AddAsync(_tenant, Support(session), new AuditIntent("support.changes_allowed", "SupportSession", session.ToString(), "The owner asked"));
        await AddAsync(_tenant, Staff("Sam"), new AuditIntent("test.store_renamed", "Store", "s1", Details: new { name = new { before = "A", after = "B" } }));
        await AddAsync(_other, Staff("Other"), new AuditIntent("test.other_tenant"));
        await AddAsync(null, Platform(), new AuditIntent("test.platform_only"));
        using var owner = await OwnerAsync();

        var page = await PageAsync(owner, $"{TenantAudit}?action=test.");
        var entries = Entries(page);

        entries.Select(entry => entry.GetProperty("action").GetString()).ShouldBe(["test.store_renamed"]);
        var all = Entries(await PageAsync(owner, TenantAudit));
        all.ShouldAllBe(entry => entry.GetProperty("tenantId").GetGuid() == _tenant);
        all.ShouldNotContain(entry => entry.GetProperty("action").GetString() == "test.other_tenant");
        var support = all.Single(entry => entry.GetProperty("action").GetString() == "support.changes_allowed");
        support.GetProperty("reason").GetString().ShouldBe("The owner asked");
        support.GetProperty("supportSessionId").GetGuid().ShouldBe(session);
        support.GetProperty("actorType").GetString().ShouldBe("platformStaff");
        support.GetProperty("ipAddress").ValueKind.ShouldBe(JsonValueKind.Null);
        support.GetProperty("userAgent").ValueKind.ShouldBe(JsonValueKind.Null);
        entries[0].GetProperty("changes").GetProperty("name").GetProperty("after").GetString().ShouldBe("B");
    }

    [Fact]
    public async Task A_member_without_audit_read_and_a_support_session_cant_read_it()
    {
        var email = SignInRows.NewEmail("max");
        await SignInRows.AddMemberWithRoleAsync(sql, _tenant, await SignInRows.AddAccountAsync(sql, email, _password), null, Permissions.Orders.Read);
        using var member = SignInRows.Browser(_api, _host);
        await SignInRows.SignedInAsync(member, email, _password);

        using var response = await member.GetAsync(TenantAudit, Token);

        await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.Forbidden, ErrorCatalogue.PermissionDenied.Code);
        PermissionCatalogue.All.Single(permission => permission.Key == Permissions.Audit.Read).IsSensitive.ShouldBeTrue();
        SupportAccess.Granted.ShouldNotContain(Permissions.Audit.Read);
    }

    [Fact]
    public async Task Filters_combine_and_pages_follow_the_cursor_newest_first()
    {
        var start = _time.GetUtcNow();
        for (var i = 0; i < 5; i++)
        {
            await AddAsync(_tenant, Staff("Sam", Guid.Parse("00000000-0000-0000-0000-00000000000a")), new AuditIntent($"test.step_{i}", "Store", "s1"));
            _time.Advance(TimeSpan.FromMinutes(1));
        }

        await AddAsync(_tenant, Staff("Lee"), new AuditIntent("test.step_x", "Store", "s2"));
        using var owner = await OwnerAsync();

        var first = await PageAsync(owner, $"{TenantAudit}?action=test.&entityType=Store&entityKey=s1&limit=2");
        var second = await PageAsync(owner, $"{TenantAudit}?action=test.&entityType=Store&entityKey=s1&limit=2&cursor={Cursor(first)}");
        var third = await PageAsync(owner, $"{TenantAudit}?action=test.&entityType=Store&entityKey=s1&limit=2&cursor={Cursor(second)}");

        Actions(first).ShouldBe(["test.step_4", "test.step_3"]);
        Actions(second).ShouldBe(["test.step_2", "test.step_1"]);
        Actions(third).ShouldBe(["test.step_0"]);
        third.GetProperty("nextCursor").ValueKind.ShouldBe(JsonValueKind.Null);

        var from = start.AddMinutes(1);
        var to = from.AddMinutes(2);
        Actions(await PageAsync(owner, $"{TenantAudit}?action=test.&from={Uri.EscapeDataString(from.ToString("O"))}&to={Uri.EscapeDataString(to.ToString("O"))}"))
            .ShouldBe(["test.step_2", "test.step_1"]);
        Actions(await PageAsync(owner, $"{TenantAudit}?action=test.step_x")).ShouldBe(["test.step_x"]);
        Actions(await PageAsync(owner, $"{TenantAudit}?action=test.&actorId=00000000-0000-0000-0000-00000000000a")).Count.ShouldBe(5);
        Actions(await PageAsync(owner, $"{TenantAudit}?action=test.&actorType=customer")).ShouldBeEmpty();
    }

    [Fact]
    public async Task Entries_at_the_same_instant_each_come_once_across_pages()
    {
        for (var i = 0; i < 3; i++)
        {
            await AddAsync(_tenant, Staff("Sam"), new AuditIntent($"test.same_{i}"));
        }

        using var owner = await OwnerAsync();
        var seen = new List<string?>();
        var url = $"{TenantAudit}?action=test.&limit=1";
        for (var page = await PageAsync(owner, url); ; page = await PageAsync(owner, $"{url}&cursor={Cursor(page)}"))
        {
            seen.AddRange(Actions(page));
            if (page.GetProperty("nextCursor").ValueKind == JsonValueKind.Null)
            {
                break;
            }
        }

        seen.ShouldBe(["test.same_0", "test.same_1", "test.same_2"], ignoreOrder: true);
        seen.Count.ShouldBe(3);
    }

    [Theory]
    [InlineData("limit=0")]
    [InlineData("limit=101")]
    [InlineData("cursor=not-a-cursor")]
    [InlineData("entityKey=s1")]
    [InlineData("actorType=robot")]
    [InlineData("actorType=1")]
    [InlineData("actorType=platformStaff,customer")]
    [InlineData("from=2026-12-02T00:00:00Z&to=2026-12-01T00:00:00Z")]
    public async Task A_bad_filter_is_refused(string filter)
    {
        using var owner = await OwnerAsync();

        using var response = await owner.GetAsync($"{TenantAudit}?{filter}", Token);

        await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.BadRequest, ErrorCatalogue.ValidationFailed.Code);
    }

    [Fact]
    public async Task Platform_staff_see_every_tenant_and_platform_only_events_with_client_details()
    {
        await AddAsync(_tenant, Staff("Sam", ip: "203.0.113.9"), new AuditIntent("test.mine"));
        await AddAsync(_other, Staff("Other"), new AuditIntent("test.other_tenant"));
        await AddAsync(null, Platform(), new AuditIntent("test.platform_only"));

        var all = Entries(await PageAsync(_admin, $"{PlatformAudit}?action=test."));
        var platformOnly = Actions(await PageAsync(_admin, $"{PlatformAudit}?action=test.&tenant=platform"));
        var other = Actions(await PageAsync(_admin, $"{PlatformAudit}?action=test.&tenant={_other}"));

        all.Select(entry => entry.GetProperty("action").GetString()).ShouldBe(["test.mine", "test.other_tenant", "test.platform_only"], ignoreOrder: true);
        var mine = all.Single(entry => entry.GetProperty("action").GetString() == "test.mine");
        mine.GetProperty("ipAddress").GetString().ShouldBe("203.0.113.9");
        mine.GetProperty("tenantName").GetString().ShouldNotBeNullOrEmpty();
        platformOnly.ShouldBe(["test.platform_only"]);
        other.ShouldBe(["test.other_tenant"]);

        using var bad = await _admin.GetAsync($"{PlatformAudit}?tenant=nobody", Token);
        await ProblemResponse.ShouldBeAsync(bad, HttpStatusCode.BadRequest, ErrorCatalogue.ValidationFailed.Code);
    }

    [Fact]
    public async Task A_demo_admin_sees_the_shared_restaurants_and_their_own_platform_entries_only()
    {
        await TenantRows.MarkSeededAsync(sql, _tenant);
        await AddAsync(_tenant, Staff("Sam", ip: "203.0.113.9"), new AuditIntent("test.seeded"));
        await AddAsync(_other, Staff("Other"), new AuditIntent("test.other_tenant"));
        await AddAsync(null, Platform(), new AuditIntent("test.platform_only"));
        using var demo = PlatformRows.Browser(_api);
        using (var signedIn = await demo.PostAsync("/api/platform/auth/demo", null, Token))
        {
            signedIn.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        var demoId = await DemoAdminIdAsync();
        await AddAsync(null, new AuditContext(ActorType.PlatformStaff, demoId, "Demo admin"), new AuditIntent("test.demo_own"));
        var entries = Entries(await PageAsync(demo, PlatformAudit));

        entries.Select(entry => entry.GetProperty("action").GetString()).ShouldContain("test.seeded");
        entries.ShouldNotContain(entry => entry.GetProperty("action").GetString() == "test.other_tenant");
        entries.ShouldNotContain(entry => entry.GetProperty("action").GetString() == "test.platform_only");
        entries.Select(entry => entry.GetProperty("action").GetString()).ShouldContain("test.demo_own");
        entries.Where(entry => entry.GetProperty("tenantId").ValueKind == JsonValueKind.Null)
            .ShouldAllBe(entry => entry.GetProperty("actorId").GetGuid() == demoId);
        entries.ShouldAllBe(entry => entry.GetProperty("ipAddress").ValueKind == JsonValueKind.Null);

        using var verify = await demo.PostAsync($"{PlatformAudit}/verify", null, Token);
        await ProblemResponse.ShouldBeAsync(verify, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked.Code);
    }

    [Fact]
    public async Task Verify_now_reports_every_chain_whole_then_the_one_that_was_tampered_with()
    {
        await AddAsync(_tenant, Staff("Sam"), new AuditIntent("test.one"));
        await AddAsync(_tenant, Staff("Sam"), new AuditIntent("test.two"));

        var clean = await VerifyAsync();
        clean.GetProperty("breaks").GetArrayLength().ShouldBe(0);

        await TamperAsync("test.two");
        var broken = (await VerifyAsync()).GetProperty("breaks").EnumerateArray().ToList();

        var found = broken.ShouldHaveSingleItem();
        found.GetProperty("tenantId").GetGuid().ShouldBe(_tenant);
        found.GetProperty("seq").GetInt64().ShouldBe(2);
    }

    [Fact]
    public async Task Verify_now_checks_the_platforms_own_chain_too()
    {
        await AddAsync(null, Platform(), new AuditIntent("test.platform"));
        await TamperAsync("test.platform");

        var found = (await VerifyAsync()).GetProperty("breaks").EnumerateArray().ToList().ShouldHaveSingleItem();

        found.GetProperty("tenantId").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task A_member_of_some_stores_sees_neither_the_log_nor_the_notices()
    {
        await AddAsync(_tenant, Staff("Sam"), new AuditIntent("test.elsewhere"));
        var email = SignInRows.NewEmail("ari");
        var member = await SignInRows.AddMemberWithRoleAsync(sql, _tenant, await SignInRows.AddAccountAsync(sql, email, _password), null, Permissions.Audit.Read);
        await using (var services = sql.CreateServices(_time))
        await using (var scope = services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);
            (await scope.ServiceProvider.GetRequiredService<DemoDbContext>().Memberships.Where(row => row.Id == member)
                .ExecuteUpdateAsync(row => row.SetProperty(value => value.AllStores, false), Token)).ShouldBe(1);
        }

        using var auditor = SignInRows.Browser(_api, _host);
        await SignInRows.SignedInAsync(auditor, email, _password);

        using var log = await auditor.GetAsync(TenantAudit, Token);
        using var notices = await auditor.GetAsync("/api/backoffice/notices", Token);
        using var dismiss = await auditor.PostAsync($"/api/backoffice/notices/{Guid.NewGuid()}/read", null, Token);

        await ProblemResponse.ShouldBeAsync(log, HttpStatusCode.Forbidden, ErrorCatalogue.AllStoresRequired.Code);
        await ProblemResponse.ShouldBeAsync(notices, HttpStatusCode.Forbidden, ErrorCatalogue.AllStoresRequired.Code);
        await ProblemResponse.ShouldBeAsync(dismiss, HttpStatusCode.Forbidden, ErrorCatalogue.AllStoresRequired.Code);
    }

    [Fact]
    public async Task Both_views_need_someone_signed_in()
    {
        using var anonymous = SignInRows.Browser(_api, _host);
        using var tenantResponse = await anonymous.GetAsync(TenantAudit, Token);
        using var platformAnonymous = PlatformRows.Browser(_api);
        using var platformResponse = await platformAnonymous.GetAsync(PlatformAudit, Token);

        tenantResponse.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        platformResponse.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private static AuditContext Staff(string name, Guid? id = null, string? ip = null) =>
        new(ActorType.StaffMember, id ?? Guid.NewGuid(), name, IpAddress: ip, UserAgent: ip is null ? null : "Firefox");

    private static AuditContext Support(Guid session) =>
        new(ActorType.PlatformStaff, Guid.NewGuid(), "Pat Support", SupportSessionId: session, IpAddress: "198.51.100.4", UserAgent: "Edge");

    private static AuditContext Platform() => new(ActorType.PlatformStaff, Guid.NewGuid(), "Quinn Admin");

    private async Task AddAsync(Guid? tenant, AuditContext actor, AuditIntent intent)
    {
        await using var services = sql.CreateServices(
            _time,
            services => services.AddScoped(_ =>
            {
                var holder = new AuditContextHolder();
                holder.Use(actor);
                return holder;
            }),
            login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        if (tenant is { } id)
        {
            scope.ServiceProvider.GetRequiredService<TenantContext>().Use(id);
        }

        await scope.ServiceProvider.GetRequiredService<IAuditWriter>().WriteAsync(intent, Token);
    }

    private async Task<Guid> DemoAdminIdAsync()
    {
        await using var services = sql.CreateServices(_time, login: DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DemoDbContext>().Set<PlatformUser>()
            .Where(user => user.IsDemo).Select(user => user.Id).SingleAsync(Token);
    }

    private async Task TamperAsync(string action)
    {
        await using var connection = await sql.OpenAsync(DbLogin.Migrator);
        await using var command = new SqlCommand("UPDATE audit.AuditLog SET Reason = N'edited' WHERE Action = @action", connection);
        command.Parameters.AddWithValue("@action", action);
        (await command.ExecuteNonQueryAsync(Token)).ShouldBe(1);
    }

    private async Task<JsonElement> VerifyAsync()
    {
        using var response = await _admin.PostAsync($"{PlatformAudit}/verify", null, Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Token);
    }

    private async Task<HttpClient> OwnerAsync()
    {
        var email = SignInRows.NewEmail("olive");
        await SignInRows.AddOwnerAsync(sql, _tenant, await SignInRows.AddAccountAsync(sql, email, _password));
        var owner = SignInRows.Browser(_api, _host);
        await SignInRows.SignedInAsync(owner, email, _password);
        return owner;
    }

    private static async Task<JsonElement> PageAsync(HttpClient browser, string url)
    {
        using var response = await browser.GetAsync(url, Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Token);
    }

    private static List<JsonElement> Entries(JsonElement page) => [.. page.GetProperty("entries").EnumerateArray()];

    private static List<string?> Actions(JsonElement page) => [.. Entries(page).Select(entry => entry.GetProperty("action").GetString())];

    private static string Cursor(JsonElement page) => Uri.EscapeDataString(page.GetProperty("nextCursor").GetString()!);
}
