using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Api.Auth;
using Demo.Data;
using Demo.Data.Connections;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.PlatformAuth;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Errors;
using Demo.Platform.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.PlatformStaff;

/// <summary>Platform staff (D1.2g, D1.2k): the list, ending a colleague's sessions and suspending them.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class PlatformStaffTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Staff = "/api/platform/staff";
    private const string MfaSetup = "/api/platform/auth/mfa/authenticator/setup";

    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    private readonly string _password = SignInRows.NewPassword();
    private WebApplicationFactory<Program> _api = null!;
    private Person _me = null!;
    private Person _colleague = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _api = sql.Api.WithWebHostBuilder(builder => builder
            .UseSetting("Demo:Enabled", "true")
            .ConfigureTestServices(services => services.AddSingleton<TimeProvider>(_time)));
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
    public async Task Staff_see_every_colleague_and_no_demo_admins()
    {
        var newcomer = await PlatformRows.AddStaffAsync(sql, SignInRows.NewEmail("casey"), _password);
        using var demo = await DemoAdminAsync();

        var staff = await ListAsync(_me.Browser);

        staff.Select(Id).ShouldBe([_me.Id, _colleague.Id, newcomer], ignoreOrder: true);
        var me = staff.Single(row => Id(row) == _me.Id);
        me.GetProperty("email").GetString().ShouldBe(_me.Email);
        me.GetProperty("isYou").GetBoolean().ShouldBeTrue();
        me.GetProperty("mfaEnabled").GetBoolean().ShouldBeTrue();
        me.GetProperty("isSuspended").GetBoolean().ShouldBeFalse();
        staff.Single(row => Id(row) == newcomer).GetProperty("mfaEnabled").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task A_demo_admin_sees_only_themselves_and_changes_nothing()
    {
        using var demo = await DemoAdminAsync();

        var row = (await ListAsync(demo)).ShouldHaveSingleItem();
        using var refused = await ActAsync(demo, _colleague.Id, "suspend");

        row.GetProperty("isYou").GetBoolean().ShouldBeTrue();
        await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked.Code);
    }

    [Fact]
    public async Task Signing_a_colleague_out_ends_their_sessions_within_5_minutes_and_they_can_sign_in_again()
    {
        using var done = await ActAsync(_me.Browser, _colleague.Id, "sign-out");
        _time.Advance(TimeSpan.FromMinutes(5));

        done.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await SessionStatusAsync(_colleague.Browser)).ShouldBe(HttpStatusCode.Unauthorized);
        (await SessionStatusAsync(_me.Browser)).ShouldBe(HttpStatusCode.OK);
        await SignInAgainAsync(_colleague);
        (await SessionStatusAsync(_colleague.Browser)).ShouldBe(HttpStatusCode.OK);
        (await ActionsAsync()).ShouldBe(["platform.signed_out_by_staff"]);
    }

    [Fact]
    public async Task A_suspended_colleague_is_signed_out_and_cant_sign_in_until_unsuspended()
    {
        using var suspended = await ActAsync(_me.Browser, _colleague.Id, "suspend");
        using var again = await ActAsync(_me.Browser, _colleague.Id, "suspend");
        _time.Advance(TimeSpan.FromMinutes(5));

        (await BodyAsync(suspended)).GetProperty("isSuspended").GetBoolean().ShouldBeTrue();
        again.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await SessionStatusAsync(_colleague.Browser)).ShouldBe(HttpStatusCode.Unauthorized);
        using (var refused = await PlatformRows.SignInAsync(_colleague.Browser, _colleague.Email, _password))
        {
            await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.Unauthorized, ErrorCatalogue.SignInFailed.Code);
        }

        await SignInAgainAsync(_me);
        using var restored = await ActAsync(_me.Browser, _colleague.Id, "unsuspend");
        (await BodyAsync(restored)).GetProperty("isSuspended").GetBoolean().ShouldBeFalse();
        await SignInAgainAsync(_colleague);
        (await ActionsAsync()).ShouldBe(["platform.staff_suspended", "platform.staff_unsuspended"]);
    }

    [Fact]
    public async Task Someone_just_suspended_cant_act_on_colleagues_in_the_minutes_before_their_session_ends()
    {
        using var suspended = await ActAsync(_me.Browser, _colleague.Id, "suspend");

        using var revenge = await ActAsync(_colleague.Browser, _me.Id, "suspend");

        revenge.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await ListAsync(_me.Browser)).Single(row => Id(row) == _me.Id).GetProperty("isSuspended").GetBoolean().ShouldBeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Someone_suspended_while_setting_mfa_up_gets_no_full_session(bool startedBefore)
    {
        var email = SignInRows.NewEmail("casey");
        var id = await PlatformRows.AddStaffAsync(sql, email, _password);
        using var browser = PlatformRows.Browser(_api);
        using var signIn = await PlatformRows.SignInAsync(browser, email, _password);
        signIn.StatusCode.ShouldBe(HttpStatusCode.OK);
        var code = "123456";
        if (startedBefore)
        {
            using var setup = await browser.PostAsync(MfaSetup, null, Token);
            code = SignInRows.CodeFor((await BodyAsync(setup)).GetProperty("sharedKey").GetString()!, _time.GetUtcNow());
        }

        using var suspended = await ActAsync(_me.Browser, id, "suspend");
        using var start = await browser.PostAsync(MfaSetup, null, Token);
        using var confirm = await browser.PostAsJsonAsync("/api/platform/auth/mfa/authenticator/confirm", new { code }, Token);

        start.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        confirm.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await ListAsync(_me.Browser)).Single(row => Id(row) == id).GetProperty("mfaEnabled").GetBoolean().ShouldBeFalse();
    }

    [Theory]
    [InlineData("sign-out")]
    [InlineData("suspend")]
    public async Task Stepping_up_doesnt_revive_a_session_a_colleague_ended(string action)
    {
        using var done = await ActAsync(_me.Browser, _colleague.Id, action);
        _time.Advance(TimeSpan.FromMinutes(1));

        using var stepUp = await _colleague.Browser.PostAsJsonAsync(
            "/api/platform/auth/step-up", new { code = SignInRows.CodeFor(_colleague.Key, _time.GetUtcNow()) }, Token);
        _time.Advance(TimeSpan.FromMinutes(5));

        stepUp.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await SessionStatusAsync(_colleague.Browser)).ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_suspended_admin_cannot_write_from_that_moment()
    {
        using var suspended = await ActAsync(_me.Browser, _colleague.Id, "suspend");

        using var created = await _colleague.Browser.PostAsJsonAsync(
            "/api/platform/tenants", new { slug = "harbor-late", name = "Late", market = "US", currency = "USD", timeZone = "America/New_York" }, Token);

        created.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Suspension_refuses_a_second_factor_that_was_already_waiting(bool recoveryCode)
    {
        var email = SignInRows.NewEmail("casey");
        var id = await PlatformRows.AddStaffAsync(sql, email, _password);
        var (key, codes) = await PlatformRows.AddMfaAsync(sql, id);
        using var browser = PlatformRows.Browser(_api);
        using var password = await PlatformRows.SignInAsync(browser, email, _password);
        password.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        using var suspended = await ActAsync(_me.Browser, id, "suspend");

        using var refused = await PlatformRows.SecondFactorAsync(
            browser, recoveryCode ? new { recoveryCode = codes[0] } : new { code = SignInRows.CodeFor(key, _time.GetUtcNow()) });

        await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.Unauthorized, ErrorCatalogue.SecondFactorFailed.Code);
    }

    [Fact]
    public async Task Failed_attempts_dont_shorten_a_suspension()
    {
        using var suspended = await ActAsync(_me.Browser, _colleague.Id, "suspend");

        for (var attempt = 0; attempt < 5; attempt++)
        {
            await using var scope = _api.Services.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<DatabaseLoginContext>().UsePlatform();
            await scope.ServiceProvider.GetRequiredService<FailedAttempts>().CountAsync<PlatformUser>(_colleague.Id, Token);
        }

        (await PlatformRows.LockoutAsync(sql, _colleague.Id)).ShouldBe((User.StaffLockEnd, 0));
    }

    [Fact]
    public async Task Suspending_someone_twice_at_the_same_time_records_it_once()
    {
        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => ActAsync(_me.Browser, _colleague.Id, "suspend")));

        responses.ShouldAllBe(response => response.StatusCode == HttpStatusCode.OK || response.StatusCode == HttpStatusCode.Conflict);
        responses.ShouldContain(response => response.StatusCode == HttpStatusCode.OK);
        (await ActionsAsync()).ShouldBe(["platform.staff_suspended"]);
        foreach (var response in responses)
        {
            response.Dispose();
        }
    }

    [Fact]
    public async Task Two_people_suspending_each_other_at_the_same_time_leave_one_working()
    {
        for (var round = 0; round < 5; round++)
        {
            var a = await SignedInAsync($"a{round}");
            var b = await SignedInAsync($"b{round}");

            var responses = await Task.WhenAll(ActAsync(a.Browser, b.Id, "suspend"), ActAsync(b.Browser, a.Id, "suspend"));

            responses.Select(response => response.StatusCode).ShouldBe([HttpStatusCode.OK, HttpStatusCode.Unauthorized], ignoreOrder: true);
            foreach (var response in responses)
            {
                response.Dispose();
            }

            a.Browser.Dispose();
            b.Browser.Dispose();
        }
    }

    [Theory]
    [InlineData("suspend")]
    [InlineData("unsuspend")]
    public async Task Nobody_suspends_or_unsuspends_themselves(string action)
    {
        using var refused = await ActAsync(_me.Browser, _me.Id, action);

        await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.Conflict, ErrorCatalogue.StaffOwnAccount.Code);
    }

    [Theory]
    [InlineData("sign-out")]
    [InlineData("suspend")]
    [InlineData("unsuspend")]
    public async Task Each_action_needs_recent_mfa_a_known_account_and_staff(string action)
    {
        using var unknown = await ActAsync(_me.Browser, Guid.NewGuid(), action);
        using var anonymous = PlatformRows.Browser(_api);
        using var stranger = await ActAsync(anonymous, _colleague.Id, action);
        _time.Advance(TimeSpan.FromMinutes(6));
        using var stale = await ActAsync(_me.Browser, _colleague.Id, action);

        await ProblemResponse.ShouldBeAsync(unknown, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
        stranger.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        await ProblemResponse.ShouldBeAsync(stale, HttpStatusCode.Forbidden, ErrorCatalogue.StepUpRequired.Code);
    }

    private static Guid Id(JsonElement row) => row.GetProperty("id").GetGuid();

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Token);
    }

    private static async Task<List<JsonElement>> ListAsync(HttpClient browser)
    {
        using var response = await browser.GetAsync(Staff, Token);
        return [.. (await BodyAsync(response)).GetProperty("staff").EnumerateArray()];
    }

    private static Task<HttpResponseMessage> ActAsync(HttpClient browser, Guid id, string action) =>
        browser.PostAsync($"{Staff}/{id}/{action}", null, Token);

    private static async Task<HttpStatusCode> SessionStatusAsync(HttpClient browser)
    {
        using var response = await browser.GetAsync("/api/platform/auth/session", Token);
        return response.StatusCode;
    }

    private async Task<List<string>> ActionsAsync()
    {
        await using var services = sql.CreateServices(_time, login: DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DemoDbContext>().AuditLog.IgnoreTenantFilter()
            .Where(entry => entry.Action.StartsWith("platform.staff_") || entry.Action == "platform.signed_out_by_staff")
            .Where(entry => entry.EntityKey == _colleague.Id.ToString() && entry.ActorId == _me.Id)
            .OrderBy(entry => entry.Seq)
            .Select(entry => entry.Action)
            .ToListAsync(Token);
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
