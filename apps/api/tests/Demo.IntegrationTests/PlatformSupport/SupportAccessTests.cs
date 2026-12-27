using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Api.Support;
using Demo.Data;
using Demo.Data.Audit;
using Demo.Data.Support;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.PlatformAuth;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Access;
using Demo.Platform.Audit;
using Demo.Platform.Errors;
using Demo.Platform.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.PlatformSupport;

/// <summary>
/// A support session on the tenant's own host (D1.2k): the one-time link from the admin app, the check on every request,
/// the fixed Platform Support set, and changes refused and recorded.
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class SupportAccessTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Sessions = "/api/platform/support-sessions";
    private const string Me = "/api/backoffice/me";

    /// <summary>What a page the admin opens reads.</summary>
    private const string Page = "/api/backoffice/settings/security/";

    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    private readonly string _password = SignInRows.NewPassword();
    private readonly string _host = $"support-{Guid.NewGuid():N}.demo.localhost";
    private WebApplicationFactory<Program> _api = null!;
    private HttpClient _admin = null!;
    private Guid _adminId;
    private Guid _tenant;
    private Guid _session;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _api = sql.Api.WithWebHostBuilder(builder => builder
            .ConfigureTestServices(services => services.AddSingleton<TimeProvider>(_time)));
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "support-access");
        await TenantRows.AddHostAsync(sql, _tenant, _host);

        var email = SignInRows.NewEmail("avery");
        _adminId = await PlatformRows.AddStaffAsync(sql, email, _password);
        var (key, _) = await PlatformRows.AddMfaAsync(sql, _adminId);
        _admin = PlatformRows.Browser(_api);
        await PlatformRows.SignedInAsync(_admin, email, _password, SignInRows.CodeFor(key, _time.GetUtcNow()));

        using var started = await _admin.PostAsJsonAsync(Sessions, new { tenantId = _tenant, reason = "Ticket 1042" }, Token);
        started.StatusCode.ShouldBe(HttpStatusCode.Created);
        _session = (await started.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("id").GetGuid();
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _api.DisposeAsync();
    }

    [Fact]
    public async Task The_link_signs_in_once_as_platform_support_in_every_store()
    {
        var code = await HandoffCodeAsync();
        using var browser = TenantBrowser();
        using var other = TenantBrowser();

        using var exchanged = await ExchangeAsync(browser, code);
        using var again = await ExchangeAsync(other, code);

        exchanged.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await ProblemResponse.ShouldBeAsync(again, HttpStatusCode.BadRequest, ErrorCatalogue.SupportHandoffInvalid.Code);
        var me = await browser.GetFromJsonAsync<JsonElement>(Me, Token);
        var adminName = (await _admin.GetFromJsonAsync<JsonElement>(Sessions, Token)).GetProperty("sessions")[0].GetProperty("adminName").GetString();
        me.GetProperty("displayName").GetString().ShouldBe($"Support: {adminName} (platform staff)");
        me.GetProperty("role").GetProperty("name").GetString().ShouldBe(SupportAccess.RoleName);
        me.GetProperty("permissions").EnumerateArray().Select(permission => permission.GetString()).ShouldBe(SupportAccess.Granted.Order(StringComparer.Ordinal));
        me.GetProperty("stores").GetProperty("allStores").GetBoolean().ShouldBeTrue();
        var support = me.GetProperty("support");
        support.GetProperty("sessionId").GetGuid().ShouldBe(_session);
        support.GetProperty("readOnly").GetBoolean().ShouldBeTrue();
        support.GetProperty("adminUrl").GetString().ShouldBe($"https://admin.demo.localhost/support?session={_session:D}");
    }

    [Fact]
    public async Task A_code_works_for_60_seconds_and_only_on_its_tenants_host()
    {
        var other = await TenantRows.AddPlacedTenantAsync(sql, "support-elsewhere");
        var otherHost = $"elsewhere-{Guid.NewGuid():N}.demo.localhost";
        await TenantRows.AddHostAsync(sql, other, otherHost);
        var code = await HandoffCodeAsync();
        using var elsewhere = SignInRows.Browser(_api, otherHost);

        using var wrongHost = await ExchangeAsync(elsewhere, code);
        _time.Advance(TimeSpan.FromSeconds(61));
        using var late = await ExchangeAsync(TenantBrowser(), code);

        await ProblemResponse.ShouldBeAsync(wrongHost, HttpStatusCode.BadRequest, ErrorCatalogue.SupportHandoffInvalid.Code);
        await ProblemResponse.ShouldBeAsync(late, HttpStatusCode.BadRequest, ErrorCatalogue.SupportHandoffInvalid.Code);
    }

    [Fact]
    public async Task Only_the_admin_with_the_open_session_gets_a_link()
    {
        using var unknown = await _admin.PostAsync($"{Sessions}/{Guid.NewGuid()}/handoff", null, Token);
        using var ended = await _admin.PostAsync($"{Sessions}/{_session}/end", null, Token);
        using var afterEnd = await _admin.PostAsync($"{Sessions}/{_session}/handoff", null, Token);

        await ProblemResponse.ShouldBeAsync(unknown, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
        ended.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await ProblemResponse.ShouldBeAsync(afterEnd, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
    }

    [Fact]
    public async Task A_colleague_gets_no_link_to_someone_elses_open_session()
    {
        using var colleague = await ColleagueAsync();

        using var refused = await colleague.PostAsync($"{Sessions}/{_session}/handoff", null, Token);
        using var own = await _admin.PostAsync($"{Sessions}/{_session}/handoff", null, Token);

        await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
        own.IsSuccessStatusCode.ShouldBeTrue();
    }

    [Fact]
    public async Task Ending_the_session_signs_the_browser_out_at_once()
    {
        using var browser = await SupportBrowserAsync();

        using var ended = await _admin.PostAsync($"{Sessions}/{_session}/end", null, Token);
        using var me = await browser.GetAsync(Me, Token);

        me.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Use_keeps_the_session_open_and_15_minutes_without_it_ends_it()
    {
        using var browser = await SupportBrowserAsync();

        _time.Advance(TimeSpan.FromMinutes(10));
        (await browser.GetAsync(Page, Token)).StatusCode.ShouldBe(HttpStatusCode.OK);
        _time.Advance(TimeSpan.FromMinutes(10));
        (await browser.GetAsync(Page, Token)).StatusCode.ShouldBe(HttpStatusCode.OK);
        _time.Advance(TimeSpan.FromMinutes(15));
        (await browser.GetAsync(Me, Token)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("orders/kitchen")]
    [InlineData("orders/unpaid")]
    [InlineData("hours")]
    public async Task A_page_that_reads_by_itself_does_not_keep_the_session_open(string list)
    {
        using var browser = await SupportBrowserAsync();
        var orders = $"/api/backoffice/stores/{Guid.NewGuid()}/{list}";

        _time.Advance(TimeSpan.FromMinutes(10));
        (await browser.GetAsync(orders, Token)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        _time.Advance(TimeSpan.FromMinutes(5));

        (await browser.GetAsync(orders, Token)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_page_that_connects_for_live_changes_does_not_keep_the_session_open()
    {
        using var browser = await SupportBrowserAsync();

        _time.Advance(TimeSpan.FromMinutes(10));
        using var connect = new HttpRequestMessage(HttpMethod.Get, "/hubs/backoffice");
        connect.Headers.Add("Origin", browser.BaseAddress!.GetLeftPart(UriPartial.Authority));
        (await browser.SendAsync(connect, Token)).StatusCode.ShouldBe(HttpStatusCode.BadRequest, "let in, but not a web socket");
        (await browser.GetAsync(Me, Token)).StatusCode.ShouldBe(HttpStatusCode.OK, "the page asks this whenever it connects");
        _time.Advance(TimeSpan.FromMinutes(5));

        (await browser.GetAsync(Me, Token)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_change_is_refused_and_recorded_with_the_admin_and_the_session()
    {
        using var browser = await SupportBrowserAsync();

        using var refused = await browser.PutAsJsonAsync("/api/backoffice/settings/security/", new { requireStaffMfa = true }, Token);
        using var read = await browser.GetAsync("/api/backoffice/settings/security/", Token);

        await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.Forbidden, ErrorCatalogue.SupportReadOnly.Code);
        read.StatusCode.ShouldBe(HttpStatusCode.OK);
        var entry = (await EntriesAsync(SupportVisits.WriteRefusedAction)).ShouldHaveSingleItem();
        entry.ActorType.ShouldBe(ActorType.PlatformStaff);
        entry.ActorId.ShouldBe(_adminId);
        entry.SupportSessionId.ShouldBe(_session);
        var details = JsonDocument.Parse(entry.Changes!).RootElement;
        details.GetProperty("method").GetString().ShouldBe("PUT");
        details.GetProperty("route").GetString().ShouldBe("/api/backoffice/settings/security/");
        (await VerifyChainsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_change_through_an_endpoint_open_to_anyone_is_refused_too()
    {
        using var browser = await SupportBrowserAsync();

        using var refused = await browser.PostAsJsonAsync("/api/auth/sign-in", new { email = "someone@example.test", password = "x" }, Token);

        await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.Forbidden, ErrorCatalogue.SupportReadOnly.Code);
        (await EntriesAsync(SupportVisits.WriteRefusedAction)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Reading_an_invite_is_not_a_change_but_accepting_one_is()
    {
        using var browser = await SupportBrowserAsync();

        using var lookup = await browser.PostAsJsonAsync("/api/auth/invites/lookup", new { token = "unknown" }, Token);

        await ProblemResponse.ShouldBeAsync(lookup, HttpStatusCode.BadRequest, ErrorCatalogue.InviteInvalid.Code);
        (await EntriesAsync(SupportVisits.WriteRefusedAction)).ShouldBeEmpty();

        using var accept = await browser.PostAsJsonAsync("/api/auth/invites/accept", new { token = "unknown", password = "x" }, Token);

        await ProblemResponse.ShouldBeAsync(accept, HttpStatusCode.Forbidden, ErrorCatalogue.SupportReadOnly.Code);
    }

    [Fact]
    public async Task The_support_cookie_lasts_until_shortly_after_the_session_ends()
    {
        var sessionEnd = _time.GetUtcNow() + SupportSession.Absolute;
        using var browser = TenantBrowser();

        using var exchanged = await ExchangeAsync(browser, await HandoffCodeAsync());

        var cookie = exchanged.Headers.GetValues("Set-Cookie").Single(header => header.StartsWith(SupportAuthentication.CookieName + "=", StringComparison.Ordinal));
        var expires = DateTimeOffset.Parse(cookie.Split(';').Select(part => part.Trim()).Single(part => part.StartsWith("expires=", StringComparison.OrdinalIgnoreCase))["expires=".Length..], CultureInfo.InvariantCulture);
        expires.ShouldBeInRange(sessionEnd + SupportSignInEndpoints.CookieGrace - TimeSpan.FromSeconds(2), sessionEnd + SupportSignInEndpoints.CookieGrace);
    }

    [Fact]
    public async Task After_the_60_minutes_the_restaurants_own_staff_can_sign_in_in_the_same_browser()
    {
        var email = SignInRows.NewEmail("olive");
        var userId = await SignInRows.AddAccountAsync(sql, email, _password);
        await SignInRows.AddMemberAsync(sql, _tenant, userId);
        using var browser = await SupportBrowserAsync();
        for (var minutes = 0; minutes < 50; minutes += 10)
        {
            _time.Advance(TimeSpan.FromMinutes(10));
            (await browser.GetAsync(Page, Token)).StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        _time.Advance(TimeSpan.FromMinutes(10));
        using var ended = await browser.GetAsync(Me, Token);
        ended.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        ended.Headers.GetValues("Set-Cookie").ShouldContain(header =>
            header.StartsWith(SupportAuthentication.CookieName + "=;", StringComparison.Ordinal) && header.Contains("1970", StringComparison.Ordinal));
        await SignInRows.SignedInAsync(browser, email, _password);
        var me = await browser.GetFromJsonAsync<JsonElement>(Me, Token);

        me.GetProperty("support").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Theory]
    [InlineData("/api/auth/mfa/")]
    [InlineData("/api/auth/sessions/")]
    public async Task The_restaurant_staffs_own_account_pages_are_refused(string path)
    {
        using var browser = await SupportBrowserAsync();

        using var response = await browser.GetAsync(path, Token);

        await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.Forbidden, ErrorCatalogue.PermissionDenied.Code);
    }

    [Fact]
    public async Task Signing_out_leaves_the_session_for_the_admin_to_end()
    {
        using var browser = await SupportBrowserAsync();

        using var signedOut = await browser.PostAsync("/api/auth/sign-out", null, Token);
        using var me = await browser.GetAsync(Me, Token);

        signedOut.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        me.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var open = await _admin.GetFromJsonAsync<JsonElement>(Sessions, Token);
        open.GetProperty("sessions").GetArrayLength().ShouldBe(1);
    }

    private async Task<HttpClient> ColleagueAsync()
    {
        var email = SignInRows.NewEmail("blake");
        var (key, _) = await PlatformRows.AddMfaAsync(sql, await PlatformRows.AddStaffAsync(sql, email, _password));
        var colleague = PlatformRows.Browser(_api);
        await PlatformRows.SignedInAsync(colleague, email, _password, SignInRows.CodeFor(key, _time.GetUtcNow()));
        return colleague;
    }

    private HttpClient TenantBrowser() => SignInRows.Browser(_api, _host);

    private async Task<string> HandoffCodeAsync()
    {
        using var response = await _admin.PostAsync($"{Sessions}/{_session}/handoff", null, Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var url = new Uri((await response.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("url").GetString()!);
        url.Host.ShouldBe(_host);
        url.AbsolutePath.ShouldBe("/manage/support");
        url.Fragment.ShouldStartWith("#code=");
        return url.Fragment["#code=".Length..];
    }

    private static Task<HttpResponseMessage> ExchangeAsync(HttpClient browser, string code) =>
        browser.PostAsJsonAsync("/api/auth/support", new { code }, Token);

    private async Task<HttpClient> SupportBrowserAsync()
    {
        var browser = TenantBrowser();
        using var exchanged = await ExchangeAsync(browser, await HandoffCodeAsync());
        exchanged.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        return browser;
    }

    private async Task<List<AuditLogEntry>> EntriesAsync(string action)
    {
        await using var services = sql.CreateServices(_time, login: DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DemoDbContext>().AuditLog.IgnoreTenantFilter().AsNoTracking()
            .Where(entry => entry.TenantId == _tenant && entry.Action == action)
            .ToListAsync(Token);
    }

    private async Task<IReadOnlyList<AuditChainBreak>> VerifyChainsAsync()
    {
        await using var services = sql.CreateServices(_time, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AuditChainVerifier>().VerifyAllAsync(Token);
    }
}
