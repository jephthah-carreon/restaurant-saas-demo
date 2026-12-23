using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Data;
using Demo.Data.Audit;
using Demo.Data.Support;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.PlatformAuth;
using Demo.IntegrationTests.Sql;
using Demo.Jobs;
using Demo.Platform.Audit;
using Demo.Platform.Errors;
using Demo.Platform.Support;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.PlatformSupport;

/// <summary>Support sessions (D1.2i–D1.2l): starting with a reason, the limits, every way one ends, and the tenant's record of it.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class SupportSessionsTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Sessions = "/api/platform/support-sessions";
    private const string Reason = "Ticket 1042: the menu page is empty";

    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    private readonly string _password = SignInRows.NewPassword();
    private WebApplicationFactory<Program> _api = null!;
    private Person _me = null!;
    private Person _colleague = null!;
    private Guid _tenant;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _api = sql.Api.WithWebHostBuilder(builder => builder
            .UseSetting("Demo:Enabled", "true")
            .ConfigureTestServices(services => services.AddSingleton<TimeProvider>(_time)));
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "support");
        _me = await SignedInAsync("avery");
        _colleague = await SignedInAsync("blake");
    }

    public async ValueTask DisposeAsync()
    {
        _me.Browser.Dispose();
        _colleague.Browser.Dispose();
        await _api.DisposeAsync();
    }

    [Fact]
    public async Task Starting_a_session_lists_it_for_staff_and_tells_the_tenants_audit_log_why()
    {
        using var response = await StartAsync(_me.Browser, _tenant, $"  {Reason} ");

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        response.Headers.Location.ShouldBeNull();
        var started = await response.Content.ReadFromJsonAsync<JsonElement>(Token);
        started.GetProperty("isYours").GetBoolean().ShouldBeTrue();
        started.GetProperty("reason").GetString().ShouldBe(Reason);
        (started.GetProperty("expiresAt").GetDateTimeOffset() - started.GetProperty("startedAt").GetDateTimeOffset())
            .ShouldBe(TimeSpan.FromMinutes(60));

        var listed = (await ListAsync(_colleague.Browser)).ShouldHaveSingleItem();
        Id(listed).ShouldBe(Id(started));
        listed.GetProperty("tenantName").GetString().ShouldBe("Tenant support");
        listed.GetProperty("isYours").GetBoolean().ShouldBeFalse();

        var entry = (await EntriesAsync()).ShouldHaveSingleItem();
        entry.Action.ShouldBe("support.session_started");
        entry.Reason.ShouldBe(Reason);
        entry.ActorId.ShouldBe(_me.Id);
        entry.SupportSessionId.ShouldBe(Id(started));
        (await VerifyChainsAsync()).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("   ")]
    [InlineData("long")]
    [InlineData(null)]
    public async Task A_reason_that_is_missing_blank_or_too_long_is_refused(string? reason)
    {
        using var response = await _me.Browser.PostAsJsonAsync(
            Sessions,
            new { tenantId = _tenant, reason = reason == "long" ? new string('x', SupportSession.MaxReasonLength + 1) : reason },
            Token);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ListAsync(_me.Browser)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Starting_needs_a_fresh_second_factor()
    {
        _time.Advance(TimeSpan.FromMinutes(6));

        using var response = await StartAsync(_me.Browser, _tenant);

        await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.Forbidden, ErrorCatalogue.StepUpRequired.Code);
    }

    [Fact]
    public async Task Only_an_active_tenant_can_be_entered()
    {
        await TenantRows.SetStatusAsync(sql, _tenant, TenantStatus.Suspended);

        using var suspended = await StartAsync(_me.Browser, _tenant);
        using var unknown = await StartAsync(_me.Browser, Guid.NewGuid());

        await ProblemResponse.ShouldBeAsync(suspended, HttpStatusCode.Conflict, ErrorCatalogue.Conflict.Code);
        await ProblemResponse.ShouldBeAsync(unknown, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
    }

    [Fact]
    public async Task An_admin_has_one_session_at_a_time()
    {
        var other = await TenantRows.AddPlacedTenantAsync(sql, "support-other");
        await StartedAsync(_me.Browser, _tenant);

        using var second = await StartAsync(_me.Browser, other);
        await StartedAsync(_colleague.Browser, _tenant);

        await ProblemResponse.ShouldBeAsync(second, HttpStatusCode.Conflict, ErrorCatalogue.SupportSessionActive.Code);
        (await ListAsync(_me.Browser)).Count.ShouldBe(2);
    }

    [Fact]
    public async Task Two_starts_at_once_open_one_session()
    {
        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => StartAsync(_me.Browser, _tenant)));

        responses.Count(response => response.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        responses.Count(response => response.StatusCode == HttpStatusCode.Conflict).ShouldBe(3);
        (await ListAsync(_me.Browser)).ShouldHaveSingleItem();
        foreach (var response in responses)
        {
            response.Dispose();
        }
    }

    [Fact]
    public async Task The_database_keeps_an_admin_to_one_open_session()
    {
        await using var services = sql.CreateServices(_time, login: DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var now = _time.GetUtcNow().UtcDateTime;
        db.SupportSessions.AddRange(
            SupportSession.Start(_me.Id, _tenant, "Avery", Reason, now), SupportSession.Start(_me.Id, _tenant, "Avery", Reason, now));

        var refused = await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync(Token));

        refused.InnerException.ShouldBeOfType<SqlException>().Number.ShouldBe(2601);
    }

    [Fact]
    public async Task Ending_your_own_session_is_manual_and_ending_it_again_changes_nothing()
    {
        var id = await StartedAsync(_me.Browser, _tenant);

        (await EndAsync(_me.Browser, id)).ShouldBe(HttpStatusCode.NoContent);
        (await EndAsync(_me.Browser, id)).ShouldBe(HttpStatusCode.NoContent);

        (await ListAsync(_me.Browser)).ShouldBeEmpty();
        await ShouldHaveEndedAsync("manual", _me.Id);
    }

    [Fact]
    public async Task A_colleague_can_end_a_session_long_after_their_second_factor()
    {
        var id = await StartedAsync(_me.Browser, _tenant);
        _time.Advance(TimeSpan.FromMinutes(6));

        (await EndAsync(_colleague.Browser, id)).ShouldBe(HttpStatusCode.NoContent);
        (await EndAsync(_colleague.Browser, Guid.NewGuid())).ShouldBe(HttpStatusCode.NotFound);

        await ShouldHaveEndedAsync("revoked", _colleague.Id);
    }

    [Fact]
    public async Task A_session_left_unused_is_gone_after_15_minutes_and_a_new_one_can_start()
    {
        await StartedAsync(_me.Browser, _tenant);
        var idleAt = _time.GetUtcNow().UtcDateTime.AddMinutes(15);
        _time.Advance(TimeSpan.FromMinutes(20));

        (await ListAsync(_me.Browser)).ShouldBeEmpty();
        await SignInAgainAsync(_me);
        await StartedAsync(_me.Browser, _tenant);

        var entries = await EntriesAsync();
        entries.Select(entry => entry.Action)
            .ShouldBe(["support.session_started", "support.session_ended", "support.session_started"]);
        entries[1].ActorId.ShouldBeNull();
        Details(entries[1]).GetProperty("endedBy").GetString().ShouldBe("idle");
        Details(entries[1]).GetProperty("endedAt").GetDateTime().ShouldBe(idleAt, TimeSpan.FromSeconds(1));
        var notice = (await NoticesAsync()).ShouldHaveSingleItem();
        notice.EndedBy.ShouldBe(SupportSessionEnd.Idle);
        notice.SupportSessionId.ShouldBe(Guid.Parse(entries[1].EntityKey!));
    }

    [Fact]
    public async Task The_worker_records_the_end_of_sessions_past_a_limit_and_leaves_the_others()
    {
        await StartedAsync(_me.Browser, _tenant);
        _time.Advance(TimeSpan.FromMinutes(10));
        await SignInAgainAsync(_colleague);
        await StartedAsync(_colleague.Browser, _tenant);
        _time.Advance(TimeSpan.FromMinutes(6));

        await RunJobAsync();
        await RunJobAsync();

        await ShouldHaveEndedAsync("idle", null);
        await SignInAgainAsync(_me);
        (await ListAsync(_me.Browser)).ShouldHaveSingleItem().GetProperty("isYours").GetBoolean().ShouldBeFalse();
        (await VerifyChainsAsync()).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("suspend")]
    [InlineData("sign-out")]
    public async Task Suspending_or_signing_out_an_admin_ends_their_session(string action)
    {
        await StartedAsync(_me.Browser, _tenant);

        using var response = await _colleague.Browser.PostAsync($"/api/platform/staff/{_me.Id}/{action}", null, Token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ListAsync(_colleague.Browser)).ShouldBeEmpty();
        await ShouldHaveEndedAsync("revoked", _colleague.Id);
        using var restarted = await StartAsync(_me.Browser, _tenant);
        restarted.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Signing_out_ends_your_session()
    {
        await StartedAsync(_me.Browser, _tenant);

        using var response = await _me.Browser.PostAsync("/api/platform/auth/sign-out", null, Token);

        response.IsSuccessStatusCode.ShouldBeTrue();
        await ShouldHaveEndedAsync("manual", _me.Id);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Suspending_or_deleting_the_tenant_ends_its_sessions(bool delete)
    {
        await StartedAsync(_me.Browser, _tenant);
        var tenant = await _colleague.Browser.GetFromJsonAsync<JsonElement>($"/api/platform/tenants/{_tenant}", Token);
        using var request = new HttpRequestMessage(
            delete ? HttpMethod.Delete : HttpMethod.Post, $"/api/platform/tenants/{_tenant}{(delete ? "" : "/suspend")}");
        request.Headers.TryAddWithoutValidation("If-Match", tenant.GetProperty("etag").GetString());

        using var response = await _colleague.Browser.SendAsync(request, Token);

        response.IsSuccessStatusCode.ShouldBeTrue();
        await ShouldHaveEndedAsync("revoked", _colleague.Id);
    }

    [Fact]
    public async Task A_demo_admin_enters_only_the_shared_restaurants_and_sees_only_their_own_session()
    {
        var seeded = await TenantRows.AddPlacedTenantAsync(sql, "support-seeded");
        await TenantRows.MarkSeededAsync(sql, seeded);
        var mine = await StartedAsync(_me.Browser, _tenant);
        using var demo = await DemoAdminAsync();

        using var refused = await StartAsync(demo, _tenant);
        var theirs = await StartedAsync(demo, seeded);

        await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked.Code);
        Id((await ListAsync(demo)).ShouldHaveSingleItem()).ShouldBe(theirs);
        (await EndAsync(demo, mine)).ShouldBe(HttpStatusCode.NotFound);
        (await EndAsync(demo, theirs)).ShouldBe(HttpStatusCode.NoContent);
    }

    [Theory]
    [InlineData("Ticket 1042: the menu page is empty again", "up to 40 characters")]
    [InlineData("see spam.example", "links")]
    [InlineData("call 0491 570 006", "contact details")]
    [InlineData("<b>menu</b>", "plain text")]
    [InlineData("the menu is bullshit", "language")]
    [InlineData("\u200B", "up to 40 characters")]
    public async Task In_a_shared_restaurant_other_visitors_read_the_reason_so_it_is_short_and_clean(string reason, string says)
    {
        await TenantRows.MarkSeededAsync(sql, _tenant);

        using var refused = await StartAsync(_me.Browser, _tenant, reason);
        var id = await StartedAsync(_me.Browser, _tenant);
        using var notAllowed = await _me.Browser.PostAsJsonAsync($"{Sessions}/{id}/allow-changes", new { reason }, Token);

        foreach (var response in new[] { refused, notAllowed })
        {
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await response.ReadProblemAsync()).GetProperty("errors").GetProperty("Reason")[0].GetString().ShouldNotBeNull().ShouldContain(says);
        }
    }

    [Fact]
    public async Task A_private_restaurants_support_reason_can_be_long_and_name_a_page()
    {
        var reason = $"The owner wrote from owner@olive.example about https://olive.example/menu {new string('x', 400)}";

        using var response = await StartAsync(_me.Browser, _tenant, reason);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task The_tenant_login_sees_only_its_own_tenants_sessions()
    {
        var other = await TenantRows.AddPlacedTenantAsync(sql, "support-other");
        await StartedAsync(_me.Browser, _tenant);
        await StartedAsync(_colleague.Browser, other);
        await using var services = sql.CreateServices(_time);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);

        var visible = await scope.ServiceProvider.GetRequiredService<DemoDbContext>().SupportSessions.ToListAsync(Token);

        visible.ShouldHaveSingleItem().TenantId.ShouldBe(_tenant);
    }

    private static Guid Id(JsonElement row) => row.GetProperty("id").GetGuid();

    private static JsonElement Details(AuditLogEntry entry) => JsonDocument.Parse(entry.Changes!).RootElement;

    private static Task<HttpResponseMessage> StartAsync(HttpClient browser, Guid tenantId, string reason = Reason) =>
        browser.PostAsJsonAsync(Sessions, new { tenantId, reason }, Token);

    private static async Task<Guid> StartedAsync(HttpClient browser, Guid tenantId)
    {
        using var response = await StartAsync(browser, tenantId);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return Id(await response.Content.ReadFromJsonAsync<JsonElement>(Token));
    }

    private static async Task<HttpStatusCode> EndAsync(HttpClient browser, Guid id)
    {
        using var response = await browser.PostAsync($"{Sessions}/{id}/end", null, Token);
        return response.StatusCode;
    }

    private static async Task<List<JsonElement>> ListAsync(HttpClient browser) =>
        [.. (await browser.GetFromJsonAsync<JsonElement>(Sessions, Token)).GetProperty("sessions").EnumerateArray()];

    private async Task ShouldHaveEndedAsync(string how, Guid? actor)
    {
        var ended = (await EntriesAsync()).Where(entry => entry.Action == "support.session_ended").ShouldHaveSingleItem();
        Details(ended).GetProperty("endedBy").GetString().ShouldBe(how);
        ended.ActorId.ShouldBe(actor);
        var notice = (await NoticesAsync()).ShouldHaveSingleItem();
        SupportSessions.Name(notice.EndedBy).ShouldBe(how);
        notice.SupportSessionId.ShouldBe(Guid.Parse(ended.EntityKey!));
    }

    private async Task<List<TenantNotice>> NoticesAsync()
    {
        await using var services = sql.CreateServices(_time, login: DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DemoDbContext>().TenantNotices.AsNoTracking()
            .Where(notice => notice.TenantId == _tenant)
            .ToListAsync(Token);
    }

    private async Task<List<AuditLogEntry>> EntriesAsync()
    {
        await using var services = sql.CreateServices(_time, login: DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DemoDbContext>().AuditLog.IgnoreTenantFilter().AsNoTracking()
            .Where(entry => entry.TenantId == _tenant && entry.EntityType == nameof(SupportSession))
            .OrderBy(entry => entry.Seq)
            .ToListAsync(Token);
    }

    private async Task RunJobAsync()
    {
        await using var services = sql.CreateServices(_time, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        await new SupportSessionLimitsJob(
            scope.ServiceProvider.GetRequiredService<DemoDbContext>(),
            scope.ServiceProvider.GetRequiredService<SupportSessions>(),
            NullLogger<SupportSessionLimitsJob>.Instance).RunAsync(Token);
    }

    private async Task<IReadOnlyList<AuditChainBreak>> VerifyChainsAsync()
    {
        await using var services = sql.CreateServices(_time, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AuditChainVerifier>().VerifyAllAsync(Token);
    }

    private async Task<HttpClient> DemoAdminAsync()
    {
        var demo = PlatformRows.Browser(_api);
        using var response = await demo.PostAsync("/api/platform/auth/demo", null, Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return demo;
    }

    private async Task<Person> SignedInAsync(string name)
    {
        var email = SignInRows.NewEmail(name);
        var id = await PlatformRows.AddStaffAsync(sql, email, _password);
        var (key, _) = await PlatformRows.AddMfaAsync(sql, id);
        var person = new Person(id, email, key, PlatformRows.Browser(_api));
        await SignInAgainAsync(person);
        return person;
    }

    private Task SignInAgainAsync(Person person) =>
        PlatformRows.SignedInAsync(person.Browser, person.Email, _password, SignInRows.CodeFor(person.Key, _time.GetUtcNow()));

    private sealed record Person(Guid Id, string Email, string Key, HttpClient Browser);
}
