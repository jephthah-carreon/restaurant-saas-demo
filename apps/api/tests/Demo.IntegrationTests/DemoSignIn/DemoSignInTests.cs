using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Data;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.PlatformAuth;
using Demo.IntegrationTests.Seed;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Audit;
using Demo.Platform.Errors;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.DemoSignIn;

/// <summary>
/// Demo sign-in (D7.2): a fixed persona key signs in a seeded demo account of this host's tenant for 2 hours (D7.5 (3));
/// on the admin host each demo sign-in gets its own temporary staff identity (D1.2m). Off unless Demo:Enabled.
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class DemoSignInTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string StepUpProbe = "/api/platform/test/step-up";

    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    private WebApplicationFactory<Program> _api = null!;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        await SeedRows.SeedAsync(sql, ownerPassword: SignInRows.NewPassword());
        _api = Api(enabled: true);
    }

    public async ValueTask DisposeAsync() => await _api.DisposeAsync();

    [Theory]
    [InlineData("owner")]
    [InlineData("manager")]
    [InlineData("reports")]
    [InlineData("auditor")]
    public async Task A_persona_signs_in_for_2_hours(string persona)
    {
        using var browser = SignInRows.Browser(_api, SeedRows.HarborGrillHost);

        using var response = await DemoAsync(browser, persona);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        body.GetProperty("mfaSetupRequired").GetBoolean().ShouldBeFalse();
        var row = (await SignInRows.SessionRowsAsync(sql)).ShouldHaveSingleItem();
        row.Id.ShouldBe(body.GetProperty("sessionId").GetGuid());
        row.ExpiresAtUtc.ShouldBe(row.CreatedAtUtc + TimeSpan.FromHours(2));
        (await PersonaKeyAsync(row.MembershipId)).ShouldBe(persona);
        (await SignInRows.ListSessionsAsync(browser)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_persona_session_ends_after_2_hours_however_active()
    {
        using var browser = SignInRows.Browser(_api, SeedRows.HarborGrillHost);
        using var signIn = await DemoAsync(browser, "owner");

        _time.Advance(TimeSpan.FromHours(1));
        using var active = await SignInRows.ListSessionsAsync(browser);
        _time.Advance(TimeSpan.FromHours(1) + TimeSpan.FromMinutes(1));
        using var ended = await SignInRows.ListSessionsAsync(browser);

        active.StatusCode.ShouldBe(HttpStatusCode.OK);
        ended.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(SeedRows.HarborGrillHost, "us-owner")]
    [InlineData(SeedRows.HarborGrillHost, "Owner")]
    [InlineData(SeedRows.HarborGrillHost, "00000000-0000-0000-0000-000000000000")]
    [InlineData(SeedRows.SunriseHost, "manager")]
    public async Task A_key_that_names_no_persona_of_this_tenant_is_not_found(string host, string persona)
    {
        using var browser = SignInRows.Browser(_api, host);

        using var response = await DemoAsync(browser, persona);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await SignInRows.SessionRowsAsync(sql)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_persona_key_on_an_account_that_is_not_a_demo_persona_is_not_found()
    {
        await using (var connection = await sql.OpenAsync())
        {
            await using var command = new SqlCommand(
                "UPDATE [identity].[User] SET IsDemoPersona = 0 WHERE Email = N'manager@harbor-grill.example.test'", connection);
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        using var browser = SignInRows.Browser(_api, SeedRows.HarborGrillHost);

        using var response = await DemoAsync(browser, "manager");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_persona_in_a_restaurant_that_requires_MFA_still_gets_a_full_session()
    {
        await SignInRows.RequireStaffMfaAsync(sql, await SeedRows.TenantIdAsync(sql, "harbor-grill"), required: true);
        using var browser = SignInRows.Browser(_api, SeedRows.HarborGrillHost);

        using var response = await DemoAsync(browser, "owner");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken))
            .GetProperty("mfaSetupRequired").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task A_persona_cannot_see_or_sign_out_the_other_visitors()
    {
        using var first = SignInRows.Browser(_api, SeedRows.HarborGrillHost);
        using var second = SignInRows.Browser(_api, SeedRows.HarborGrillHost);
        using var firstSignIn = await DemoAsync(first, "owner");
        using var secondSignIn = await DemoAsync(second, "owner");

        var firstSession = (await firstSignIn.Content.ReadFromJsonAsync<SignInBody>(TestContext.Current.CancellationToken))!.SessionId;

        using var response = await second.PostAsync("/api/auth/sessions/sign-out-others", null, TestContext.Current.CancellationToken);
        using var revoke = await second.DeleteAsync($"/api/auth/sessions/{firstSession}", TestContext.Current.CancellationToken);
        var listed = await second.GetFromJsonAsync<SessionListBody>("/api/auth/sessions", TestContext.Current.CancellationToken);

        await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.Forbidden, ErrorCatalogue.DemoPersona.Code);
        revoke.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        listed!.Sessions.ShouldHaveSingleItem().IsCurrent.ShouldBeTrue();
        (await SignInRows.ListSessionsAsync(first)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Each_visitor_on_a_shared_persona_is_audited_with_their_own_demo_session()
    {
        using var first = SignInRows.Browser(_api, SeedRows.HarborGrillHost);
        using var second = SignInRows.Browser(_api, SeedRows.HarborGrillHost);
        var firstSession = await SessionIdAsync(await DemoAsync(first, "owner"));
        var secondSession = await SessionIdAsync(await DemoAsync(second, "owner"));
        var tenant = await SeedRows.TenantIdAsync(sql, "harbor-grill");
        var stores = await InTenantAsync(tenant, db => db.Stores.OrderBy(store => store.Slug).Select(store => store.Id).Take(2).ToListAsync(TestContext.Current.CancellationToken));

        using var firstRename = await first.PutAsync($"/api/backoffice/test/stores/{stores[0]}", null, TestContext.Current.CancellationToken);
        using var secondRename = await second.PutAsync($"/api/backoffice/test/stores/{stores[1]}", null, TestContext.Current.CancellationToken);
        var probe = await first.GetFromJsonAsync<AuditContextProbe>("/api/backoffice/test/audit-context", TestContext.Current.CancellationToken);

        firstRename.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        secondRename.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        probe!.DemoSessionId.ShouldBe(firstSession);
        var entries = await InTenantAsync(tenant, db => db.AuditLog.Where(row => row.Action == "store.updated").ToListAsync(TestContext.Current.CancellationToken));
        entries.Single(row => row.EntityKey!.Contains(stores[0].ToString(), StringComparison.OrdinalIgnoreCase)).DemoSessionId.ShouldBe(firstSession);
        entries.Single(row => row.EntityKey!.Contains(stores[1].ToString(), StringComparison.OrdinalIgnoreCase)).DemoSessionId.ShouldBe(secondSession);
        entries.ShouldAllBe(row => row.ActorType == ActorType.StaffMember && row.ChainVersion == 2);
    }

    [Fact]
    public async Task The_password_path_still_refuses_a_persona()
    {
        using var browser = SignInRows.Browser(_api, SeedRows.HarborGrillHost);

        using var response = await SignInRows.SignInAsync(browser, "owner@harbor-grill.example.test", string.Empty.PadLeft(12, 'x'));

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task With_demo_off_every_demo_endpoint_is_not_found()
    {
        await using var off = Api(enabled: false);
        using var tenant = SignInRows.Browser(off, SeedRows.HarborGrillHost);
        using var admin = PlatformRows.Browser(off);

        using var persona = await DemoAsync(tenant, "owner");
        using var platform = await admin.PostAsync("/api/platform/auth/demo", null, TestContext.Current.CancellationToken);

        persona.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        platform.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Turning_the_demo_off_ends_the_demo_sessions_that_are_open()
    {
        using var persona = SignInRows.Browser(_api, SeedRows.HarborGrillHost);
        using var personaSignIn = await DemoAsync(persona, "owner");
        using var admin = PlatformRows.Browser(_api);
        using var adminSignIn = await admin.PostAsync("/api/platform/auth/demo", null, TestContext.Current.CancellationToken);
        (await SignInRows.ListSessionsAsync(persona)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.GetAsync("/api/platform/visitor-restaurant", TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.OK);

        _api.Services.GetRequiredService<IConfiguration>()["Demo:Enabled"] = "false";

        (await SignInRows.ListSessionsAsync(persona)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await admin.GetAsync("/api/platform/visitor-restaurant", TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var visitor = SignInRows.Browser(_api, SeedRows.HarborGrillHost);
        (await visitor.PostAsync("/api/auth/visit", null, TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_platform_demo_sign_in_gets_its_own_temporary_staff_identity_with_full_access_for_2_hours()
    {
        using var first = PlatformRows.Browser(_api);
        using var second = PlatformRows.Browser(_api);

        using var firstSignIn = await first.PostAsync("/api/platform/auth/demo", null, TestContext.Current.CancellationToken);
        using var secondSignIn = await second.PostAsync("/api/platform/auth/demo", null, TestContext.Current.CancellationToken);
        var session = await first.GetFromJsonAsync<JsonElement>("/api/platform/auth/session", TestContext.Current.CancellationToken);
        _time.Advance(TimeSpan.FromMinutes(10));
        using var tenants = await first.GetAsync("/api/platform/tenants", TestContext.Current.CancellationToken);
        using var stepUp = await first.GetAsync(StepUpProbe, TestContext.Current.CancellationToken);
        _time.Advance(TimeSpan.FromHours(2));
        using var ended = await first.GetAsync("/api/platform/tenants", TestContext.Current.CancellationToken);

        firstSignIn.StatusCode.ShouldBe(HttpStatusCode.OK);
        secondSignIn.StatusCode.ShouldBe(HttpStatusCode.OK);
        session.GetProperty("displayName").GetString()!.ShouldMatch(@"^Demo admin #\d{4}$");
        session.GetProperty("mfaSetupRequired").GetBoolean().ShouldBeFalse();
        session.GetProperty("isDemo").GetBoolean().ShouldBeTrue();
        tenants.StatusCode.ShouldBe(HttpStatusCode.OK);
        stepUp.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        ended.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await DemoAdminCountAsync()).ShouldBe(2);
    }

    [Fact]
    public async Task Demo_staff_identities_older_than_24_hours_are_deleted_at_the_next_demo_sign_in()
    {
        using var first = PlatformRows.Browser(_api);
        using var old = await first.PostAsync("/api/platform/auth/demo", null, TestContext.Current.CancellationToken);
        _time.Advance(TimeSpan.FromHours(24) + TimeSpan.FromMinutes(1));
        using var second = PlatformRows.Browser(_api);

        using var fresh = await second.PostAsync("/api/platform/auth/demo", null, TestContext.Current.CancellationToken);

        fresh.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await DemoAdminCountAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task An_expired_demo_admins_unended_support_session_is_ended_with_a_notice_before_it_is_deleted()
    {
        await SeedRows.SeedAsync(sql, ownerPassword: null, adminPassword: SignInRows.NewPassword());
        var tenant = await SeededTenantAsync();
        using var first = PlatformRows.Browser(_api);
        using var old = await first.PostAsync("/api/platform/auth/demo", null, TestContext.Current.CancellationToken);
        using var started = await first.PostAsJsonAsync(
            "/api/platform/support-sessions", new { tenantId = tenant, reason = "Looking around" }, TestContext.Current.CancellationToken);
        started.StatusCode.ShouldBe(HttpStatusCode.Created);
        _time.Advance(TimeSpan.FromHours(24) + TimeSpan.FromMinutes(1));
        using var second = PlatformRows.Browser(_api);

        using var fresh = await second.PostAsync("/api/platform/auth/demo", null, TestContext.Current.CancellationToken);

        fresh.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await DemoAdminCountAsync()).ShouldBe(1);

        await using var services = sql.CreateServices(_time, login: DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        (await db.TenantNotices.IgnoreTenantFilter().CountAsync(notice => notice.TenantId == tenant && notice.Reason == "Looking around", TestContext.Current.CancellationToken))
            .ShouldBe(1);
        (await db.AuditLog.IgnoreTenantFilter().CountAsync(entry => entry.TenantId == tenant && entry.Action == "support.session_ended", TestContext.Current.CancellationToken))
            .ShouldBe(1);
    }

    [Fact]
    public async Task The_demo_cleanup_keeps_real_staff_and_demo_admins_younger_than_24_hours()
    {
        await SeedRows.SeedAsync(sql, ownerPassword: null, adminPassword: SignInRows.NewPassword());
        using var first = PlatformRows.Browser(_api);
        using var young = await first.PostAsync("/api/platform/auth/demo", null, TestContext.Current.CancellationToken);
        _time.Advance(TimeSpan.FromHours(25));
        using var second = PlatformRows.Browser(_api);
        using var recent = await second.PostAsync("/api/platform/auth/demo", null, TestContext.Current.CancellationToken);
        _time.Advance(TimeSpan.FromHours(23));
        using var third = PlatformRows.Browser(_api);

        using var fresh = await third.PostAsync("/api/platform/auth/demo", null, TestContext.Current.CancellationToken);

        fresh.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await DemoAdminCountAsync()).ShouldBe(2);
        (await StaffCountAsync("admin@test-accounts.example.test")).ShouldBe(1);
    }

    private WebApplicationFactory<Program> Api(bool enabled) => sql.Api.WithWebHostBuilder(builder =>
    {
        builder.UseSetting("Demo:Enabled", enabled ? "true" : "false");
        builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(_time));
    });

    private static async Task<Guid> SessionIdAsync(HttpResponseMessage signIn)
    {
        using (signIn)
        {
            signIn.StatusCode.ShouldBe(HttpStatusCode.OK);
            return (await signIn.Content.ReadFromJsonAsync<SignInBody>(TestContext.Current.CancellationToken))!.SessionId;
        }
    }

    private async Task<T> InTenantAsync<T>(Guid tenantId, Func<DemoDbContext, Task<T>> work)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        return await work(scope.ServiceProvider.GetRequiredService<DemoDbContext>());
    }

    private static Task<HttpResponseMessage> DemoAsync(HttpClient browser, string persona) =>
        browser.PostAsync($"/api/auth/demo/{Uri.EscapeDataString(persona)}", null, TestContext.Current.CancellationToken);

    private async Task<string?> PersonaKeyAsync(Guid membershipId)
    {
        await using var connection = await sql.OpenAsync(DbLogin.PlatformApi);
        await using var command = new SqlCommand("SELECT DemoPersonaKey FROM app.Membership WHERE Id = @id", connection);
        command.Parameters.AddWithValue("@id", membershipId);
        return (string?)await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
    }

    private async Task<int> StaffCountAsync(string email)
    {
        await using var connection = await sql.OpenAsync();
        await using var command = new SqlCommand("SELECT COUNT(*) FROM [platform].PlatformUser WHERE Email = @email AND IsDemo = 0", connection);
        command.Parameters.AddWithValue("@email", email);
        return (int)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    private async Task<Guid> SeededTenantAsync()
    {
        await using var connection = await sql.OpenAsync();
        await using var command = new SqlCommand("SELECT TOP 1 Id FROM [platform].Tenant WHERE IsSeeded = 1 ORDER BY Slug", connection);
        return (Guid)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    private async Task<int> DemoAdminCountAsync()
    {
        await using var connection = await sql.OpenAsync();
        await using var command = new SqlCommand("SELECT COUNT(*) FROM [platform].PlatformUser WHERE IsDemo = 1", connection);
        return (int)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }
}
