using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Data;
using Demo.Data.Audit;
using Demo.Data.Support;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.PlatformAuth;
using Demo.IntegrationTests.Reporting;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Audit;
using Demo.Platform.Errors;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.PlatformSupport;

/// <summary>
/// "Allow changes" on a support session (D1.2i) and the notice the restaurant's Owner gets when a session ends (D1.2j).
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class SupportChangesTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Sessions = "/api/platform/support-sessions";
    private const string Me = "/api/backoffice/me";
    private const string Notices = "/api/backoffice/notices";
    private const string Security = "/api/backoffice/settings/security/";
    private const string Devices = "/api/backoffice/devices";
    private const string Why = "The owner asked us to turn on MFA";

    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    private readonly string _password = SignInRows.NewPassword();
    private readonly string _host = $"changes-{Guid.NewGuid():N}.demo.localhost";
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
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "support-changes");
        await TenantRows.AddHostAsync(sql, _tenant, _host);

        var email = SignInRows.NewEmail("avery");
        _adminId = await PlatformRows.AddStaffAsync(sql, email, _password);
        var (key, _) = await PlatformRows.AddMfaAsync(sql, _adminId);
        _admin = PlatformRows.Browser(_api);
        await PlatformRows.SignedInAsync(_admin, email, _password, SignInRows.CodeFor(key, _time.GetUtcNow()));
        _session = await StartAsync(_tenant);
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _api.DisposeAsync();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("long")]
    public async Task Allowing_changes_needs_a_reason(string? reason)
    {
        using var response = await _admin.PostAsJsonAsync(
            $"{Sessions}/{_session}/allow-changes",
            new { reason = reason == "long" ? new string('x', 501) : reason },
            Token);

        await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.BadRequest, ErrorCatalogue.ValidationFailed.Code);
        (await EntriesAsync(SupportSessions.ChangesAllowedAction)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Allowing_changes_needs_a_fresh_second_factor()
    {
        _time.Advance(TimeSpan.FromMinutes(6));

        using var response = await AllowAsync();

        await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.Forbidden, ErrorCatalogue.StepUpRequired.Code);
    }

    [Fact]
    public async Task Only_your_own_open_session_can_be_allowed_changes()
    {
        using var unknown = await _admin.PostAsJsonAsync($"{Sessions}/{Guid.NewGuid()}/allow-changes", new { reason = Why }, Token);
        using var ended = await _admin.PostAsync($"{Sessions}/{_session}/end", null, Token);
        using var afterEnd = await AllowAsync();

        await ProblemResponse.ShouldBeAsync(unknown, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
        ended.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await ProblemResponse.ShouldBeAsync(afterEnd, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
    }

    [Fact]
    public async Task A_colleague_cannot_allow_changes_in_someone_elses_open_session()
    {
        using var colleague = await ColleagueAsync();

        using var refused = await colleague.PostAsJsonAsync($"{Sessions}/{_session}/allow-changes", new { reason = Why }, Token);

        await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
        using var browser = await SupportBrowserAsync();
        using var change = await browser.PutAsJsonAsync(Security, new { requireStaffMfa = true }, Token);
        await ProblemResponse.ShouldBeAsync(change, HttpStatusCode.Forbidden, ErrorCatalogue.SupportReadOnly.Code);
    }

    [Fact]
    public async Task Once_allowed_a_change_goes_through_as_the_admin_in_the_session_and_the_reason_is_recorded_once()
    {
        using var browser = await SupportBrowserAsync();

        using var allowed = await AllowAsync();
        using var again = await AllowAsync();
        using var changed = await browser.PutAsJsonAsync(Security, new { requireStaffMfa = true }, Token);

        allowed.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        again.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        changed.StatusCode.ShouldBe(HttpStatusCode.OK);
        var allowance = (await EntriesAsync(SupportSessions.ChangesAllowedAction)).ShouldHaveSingleItem();
        allowance.Reason.ShouldBe(Why);
        allowance.ActorId.ShouldBe(_adminId);
        allowance.SupportSessionId.ShouldBe(_session);
        var change = (await SessionEntriesAsync()).Where(entry => !entry.Action.StartsWith("support.", StringComparison.Ordinal)).ShouldHaveSingleItem();
        change.ActorType.ShouldBe(ActorType.PlatformStaff);
        change.ActorId.ShouldBe(_adminId);
        (await browser.GetFromJsonAsync<JsonElement>(Me, Token)).GetProperty("support").GetProperty("readOnly").GetBoolean().ShouldBeFalse();
        var listed = (await _admin.GetFromJsonAsync<JsonElement>(Sessions, Token)).GetProperty("sessions")[0];
        listed.GetProperty("changesAllowed").GetBoolean().ShouldBeTrue();
        (await VerifyChainsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Off_limits_changes_and_signing_in_as_staff_stay_refused_after_changes_are_allowed()
    {
        using var browser = await SupportBrowserAsync();
        (await AllowAsync()).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using var invite = await browser.PostAsJsonAsync("/api/backoffice/staff/invites", new { email = "new@example.test" }, Token);
        using var signIn = await browser.PostAsJsonAsync("/api/auth/sign-in", new { email = "someone@example.test", password = "x" }, Token);

        await ProblemResponse.ShouldBeAsync(invite, HttpStatusCode.Forbidden, ErrorCatalogue.PermissionDenied.Code);
        await ProblemResponse.ShouldBeAsync(signIn, HttpStatusCode.Forbidden, ErrorCatalogue.SupportReadOnly.Code);
        var refused = await EntriesAsync(SupportVisits.WriteRefusedAction);
        refused.Select(entry => JsonDocument.Parse(entry.Changes!).RootElement.GetProperty("route").GetString())
            .ShouldBe(["/api/backoffice/staff/invites", "/api/auth/sign-in"], ignoreOrder: true);
    }

    [Fact]
    public async Task A_customer_can_be_erased_only_once_changes_are_allowed()
    {
        var customer = await SalesRows.InTenantAsync(sql, _tenant, async db =>
        {
            var row = db.Customers.Add(new() { Name = "Ana Reyes", FirstOrderAtUtc = DateTime.UtcNow, LastOrderAtUtc = DateTime.UtcNow }).Entity;
            await db.SaveChangesAsync(Token);
            return row.Id;
        });
        var erase = $"/api/backoffice/customers/{customer}/erase";
        using var browser = await SupportBrowserAsync();

        (await RefusalAsync()).ShouldNotBeNull().ShouldContain("only look");
        using var readOnly = await browser.PostAsync(erase, null, Token);
        (await AllowAsync()).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await RefusalAsync()).ShouldBeNull();
        using var allowed = await browser.PostAsync(erase, null, Token);

        await ProblemResponse.ShouldBeAsync(readOnly, HttpStatusCode.Forbidden, ErrorCatalogue.SupportReadOnly.Code);
        allowed.StatusCode.ShouldBe(HttpStatusCode.NoContent, await allowed.Content.ReadAsStringAsync(Token));
        (await SalesRows.InTenantAsync(sql, _tenant, db => db.Customers.SingleAsync(row => row.Id == customer, Token))).Name.ShouldBeNull();
        var entry = (await EntriesAsync("customer.erased")).ShouldHaveSingleItem();
        (entry.ActorId, entry.SupportSessionId).ShouldBe((_adminId, _session));

        async Task<string?> RefusalAsync() =>
            (await browser.GetFromJsonAsync<JsonElement>($"/api/backoffice/customers/{customer}", Token)).GetProperty("eraseRefusal").GetString();
    }

    [Fact]
    public async Task When_the_session_ends_the_owner_is_told_who_why_when_how_and_what_changed()
    {
        using var owner = await OwnerAsync();
        using var browser = await SupportBrowserAsync();
        (await AllowAsync()).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await browser.PutAsJsonAsync(Security, new { requireStaffMfa = true }, Token)).StatusCode.ShouldBe(HttpStatusCode.OK);
        _time.Advance(TimeSpan.FromMinutes(5));

        (await _admin.PostAsync($"{Sessions}/{_session}/end", null, Token)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var notice = (await owner.GetFromJsonAsync<JsonElement>(Notices, Token)).GetProperty("notices").EnumerateArray().ShouldHaveSingleItem();

        notice.GetProperty("kind").GetString().ShouldBe("support_session_ended");
        notice.GetProperty("adminName").GetString().ShouldNotBeNullOrWhiteSpace();
        notice.GetProperty("reason").GetString().ShouldBe("Ticket 1042");
        notice.GetProperty("endedBy").GetString().ShouldBe("manual");
        (notice.GetProperty("endedAt").GetDateTimeOffset() - notice.GetProperty("startedAt").GetDateTimeOffset()).ShouldBe(TimeSpan.FromMinutes(5));
        notice.GetProperty("changesAllowed").GetBoolean().ShouldBeTrue();
        notice.GetProperty("read").GetBoolean().ShouldBeFalse();
        var actions = notice.GetProperty("changes").EnumerateArray().Select(change => change.GetProperty("action").GetString()).ToList();
        notice.GetProperty("changes").EnumerateArray()
            .Single(change => change.GetProperty("action").GetString() == SupportSessions.ChangesAllowedAction)
            .GetProperty("reason").GetString().ShouldBe(Why);
        actions.ShouldNotContain(SupportSessions.StartedAction);
        actions.ShouldNotContain(SupportSessions.EndedAction);
        actions.Count(action => !action!.StartsWith("support.", StringComparison.Ordinal)).ShouldBe(1);
    }

    [Fact]
    public async Task A_notice_says_changes_were_allowed_from_the_audit_entry_however_many_came_after_it()
    {
        using var owner = await OwnerAsync();
        using var browser = await SupportBrowserAsync();
        (await AllowAsync()).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await browser.PutAsJsonAsync(Security, new { requireStaffMfa = true }, Token)).StatusCode.ShouldBe(HttpStatusCode.OK);
        for (var i = 0; i < 51; i++)
        {
            using var refused = await browser.PostAsJsonAsync("/api/backoffice/staff/invites", new { email = $"n{i}@example.test" }, Token);
            refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        (await _admin.PostAsync($"{Sessions}/{_session}/end", null, Token)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        // As if the end read the session just before changes were allowed.
        await using (var services = sql.CreateServices(_time, login: DbLogin.PlatformApi))
        await using (var scope = services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<DemoDbContext>().TenantNotices.IgnoreTenantFilter()
                .Where(notice => notice.SupportSessionId == _session)
                .ExecuteUpdateAsync(notice => notice.SetProperty(row => row.ChangesAllowed, false), Token);
        }

        var notice = (await owner.GetFromJsonAsync<JsonElement>(Notices, Token)).GetProperty("notices").EnumerateArray().ShouldHaveSingleItem();

        notice.GetProperty("changesAllowed").GetBoolean().ShouldBeTrue();
        notice.GetProperty("moreChanges").GetBoolean().ShouldBeTrue();
        var changes = notice.GetProperty("changes").EnumerateArray().Select(change => change.GetProperty("action").GetString()).ToList();
        changes.Count.ShouldBe(50);
        changes.Count(action => action != SupportVisits.WriteRefusedAction).ShouldBeGreaterThanOrEqualTo(2, "what it changed comes before what it was refused");
    }

    [Fact]
    public async Task The_owner_dismisses_a_notice_once_and_only_their_restaurants()
    {
        var other = await TenantRows.AddPlacedTenantAsync(sql, "support-changes-other");
        using var owner = await OwnerAsync();
        (await _admin.PostAsync($"{Sessions}/{_session}/end", null, Token)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var otherSession = await StartAsync(other);
        (await _admin.PostAsync($"{Sessions}/{otherSession}/end", null, Token)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var listed = (await owner.GetFromJsonAsync<JsonElement>(Notices, Token)).GetProperty("notices").EnumerateArray().ShouldHaveSingleItem();
        var otherNotice = await NoticeIdAsync(other);

        using var read = await owner.PostAsync($"{Notices}/{listed.GetProperty("id").GetGuid()}/read", null, Token);
        using var readAgain = await owner.PostAsync($"{Notices}/{listed.GetProperty("id").GetGuid()}/read", null, Token);
        using var elsewhere = await owner.PostAsync($"{Notices}/{otherNotice}/read", null, Token);

        read.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        readAgain.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await ProblemResponse.ShouldBeAsync(elsewhere, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
        (await owner.GetFromJsonAsync<JsonElement>(Notices, Token)).GetProperty("notices")[0].GetProperty("read").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task A_support_session_and_staff_without_the_audit_log_cannot_see_the_notices()
    {
        var email = SignInRows.NewEmail("riley");
        await SignInRows.AddMemberAsync(sql, _tenant, await SignInRows.AddAccountAsync(sql, email, _password));
        using var member = SignInRows.Browser(_api, _host);
        await SignInRows.SignedInAsync(member, email, _password);
        using var browser = await SupportBrowserAsync();

        using var asSupport = await browser.GetAsync(Notices, Token);
        using var asMember = await member.GetAsync(Notices, Token);

        await ProblemResponse.ShouldBeAsync(asSupport, HttpStatusCode.Forbidden, ErrorCatalogue.PermissionDenied.Code);
        await ProblemResponse.ShouldBeAsync(asMember, HttpStatusCode.Forbidden, ErrorCatalogue.PermissionDenied.Code);
    }

    [Fact]
    public async Task Two_requests_to_allow_changes_at_once_are_recorded_once()
    {
        var both = await Task.WhenAll(AllowAsync(), AllowAsync());

        both.ShouldAllBe(response => response.StatusCode == HttpStatusCode.NoContent);
        (await EntriesAsync(SupportSessions.ChangesAllowedAction)).ShouldHaveSingleItem();
        (await VerifyChainsAsync()).ShouldBeEmpty();
    }

    private async Task<HttpClient> ColleagueAsync()
    {
        var email = SignInRows.NewEmail("blake");
        var (key, _) = await PlatformRows.AddMfaAsync(sql, await PlatformRows.AddStaffAsync(sql, email, _password));
        var colleague = PlatformRows.Browser(_api);
        await PlatformRows.SignedInAsync(colleague, email, _password, SignInRows.CodeFor(key, _time.GetUtcNow()));
        return colleague;
    }

    private Task<HttpResponseMessage> AllowAsync() =>
        _admin.PostAsJsonAsync($"{Sessions}/{_session}/allow-changes", new { reason = Why }, Token);

    [Fact]
    public async Task In_a_shared_demo_restaurant_only_a_session_allowed_changes_may_change_devices()
    {
        await TenantRows.AddStoreAsync(sql, _tenant, "shared-store");
        using var browser = await SupportBrowserAsync();
        using var owner = await OwnerAsync();
        var storeId = (await browser.GetFromJsonAsync<JsonElement>(Me, Token)).GetProperty("stores").GetProperty("open")[0].GetProperty("id").GetGuid();
        await TenantRows.MarkSeededAsync(sql, _tenant);

        var before = await browser.GetFromJsonAsync<JsonElement>(Devices, Token);
        using var readOnly = await browser.PostAsJsonAsync(Devices, new { storeId, type = "pos", name = "Till" }, Token);
        (await AllowAsync()).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var after = await browser.GetFromJsonAsync<JsonElement>(Devices, Token);
        using var added = await browser.PostAsJsonAsync(Devices, new { storeId, type = "pos", name = "Till" }, Token);
        using var staff = await owner.PostAsJsonAsync(Devices, new { storeId, type = "pos", name = "Two" }, Token);
        using var unfit = await browser.PostAsJsonAsync(Devices, new { storeId, type = "pos", name = "See www.example.com" }, Token);
        using var rename = new HttpRequestMessage(HttpMethod.Put, added.Headers.Location)
        {
            Content = JsonContent.Create(new { name = "Call 312 555 0101", allowCash = true, idleResetSeconds = 60 }),
        };
        rename.Headers.IfMatch.Add(added.Headers.ETag!);
        using var unfitRename = await browser.SendAsync(rename, Token);

        before.GetProperty("canChange").GetBoolean().ShouldBeFalse();
        await ProblemResponse.ShouldBeAsync(readOnly, HttpStatusCode.Forbidden, ErrorCatalogue.SupportReadOnly.Code);
        after.GetProperty("canChange").GetBoolean().ShouldBeTrue();
        after.GetProperty("readOnlyReason").ValueKind.ShouldBe(JsonValueKind.Null);
        added.StatusCode.ShouldBe(HttpStatusCode.Created);
        await ProblemResponse.ShouldBeAsync(staff, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked.Code);
        // Other visitors read the names here.
        (await unfit.Content.ReadAsStringAsync(Token)).ShouldContain("leave out links");
        (await unfitRename.Content.ReadAsStringAsync(Token)).ShouldContain("leave out contact details");
    }

    private async Task<Guid> StartAsync(Guid tenant)
    {
        using var started = await _admin.PostAsJsonAsync(Sessions, new { tenantId = tenant, reason = "Ticket 1042" }, Token);
        started.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await started.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("id").GetGuid();
    }

    private async Task<HttpClient> OwnerAsync()
    {
        var email = SignInRows.NewEmail("olive");
        await SignInRows.AddOwnerAsync(sql, _tenant, await SignInRows.AddAccountAsync(sql, email, _password));
        var owner = SignInRows.Browser(_api, _host);
        await SignInRows.SignedInAsync(owner, email, _password);
        return owner;
    }

    private async Task<HttpClient> SupportBrowserAsync()
    {
        using var handoff = await _admin.PostAsync($"{Sessions}/{_session}/handoff", null, Token);
        handoff.StatusCode.ShouldBe(HttpStatusCode.OK);
        var url = new Uri((await handoff.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("url").GetString()!);
        var browser = SignInRows.Browser(_api, _host);
        using var exchanged = await browser.PostAsJsonAsync("/api/auth/support", new { code = url.Fragment["#code=".Length..] }, Token);
        exchanged.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        return browser;
    }

    private async Task<Guid> NoticeIdAsync(Guid tenant)
    {
        await using var services = sql.CreateServices(_time, login: DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DemoDbContext>().TenantNotices
            .Where(notice => notice.TenantId == tenant)
            .Select(notice => notice.Id)
            .SingleAsync(Token);
    }

    private Task<List<AuditLogEntry>> EntriesAsync(string action) => QueryAsync(entry => entry.Action == action);

    private Task<List<AuditLogEntry>> SessionEntriesAsync() => QueryAsync(entry => entry.SupportSessionId == _session);

    private async Task<List<AuditLogEntry>> QueryAsync(System.Linq.Expressions.Expression<Func<AuditLogEntry, bool>> filter)
    {
        await using var services = sql.CreateServices(_time, login: DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DemoDbContext>().AuditLog.IgnoreTenantFilter().AsNoTracking()
            .Where(entry => entry.TenantId == _tenant)
            .Where(filter)
            .ToListAsync(Token);
    }

    private async Task<IReadOnlyList<AuditChainBreak>> VerifyChainsAsync()
    {
        await using var services = sql.CreateServices(_time, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AuditChainVerifier>().VerifyAllAsync(Token);
    }
}
