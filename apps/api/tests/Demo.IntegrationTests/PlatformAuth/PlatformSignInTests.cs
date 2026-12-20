using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Api.Security;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Errors;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.PlatformAuth;

/// <summary>
/// Platform staff sign in on the admin host only, with their own cookie, mandatory MFA and short sessions (D1.2c,
/// D7.3 (3), D7.5 (3)).
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class PlatformSignInTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    private readonly string _password = SignInRows.NewPassword();
    private readonly string _tenantHost = $"p-{Guid.NewGuid():N}.demo.localhost";
    private WebApplicationFactory<Program> _api = null!;
    private string _email = string.Empty;
    private Guid _userId;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _api = sql.Api.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(_time)));
        _email = SignInRows.NewEmail("staff");
        _userId = await PlatformRows.AddStaffAsync(sql, _email, _password);
        var tenant = await TenantRows.AddPlacedTenantAsync(sql, "plat");
        await TenantRows.AddHostAsync(sql, tenant, _tenantHost);
    }

    public async ValueTask DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task Without_MFA_the_password_gives_a_session_that_can_only_set_MFA_up()
    {
        using var browser = PlatformRows.Browser(_api);

        using var signIn = await PlatformRows.SignInAsync(browser, _email, _password);
        var session = await SessionAsync(browser);
        using var tenants = await browser.GetAsync("/api/platform/tenants", TestContext.Current.CancellationToken);

        signIn.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ReadAsync(signIn)).GetProperty("mfaSetupRequired").GetBoolean().ShouldBeTrue();
        session.GetProperty("mfaSetupRequired").GetBoolean().ShouldBeTrue();
        session.GetProperty("email").GetString().ShouldBe(_email);
        await ProblemResponse.ShouldBeAsync(tenants, HttpStatusCode.Forbidden, ErrorCatalogue.MfaSetupRequired.Code);
    }

    [Fact]
    public async Task The_session_cookie_is_host_only_strict_and_named_for_the_platform()
    {
        using var browser = PlatformRows.Browser(_api);

        using var signIn = await PlatformRows.SignInAsync(browser, _email, _password);

        var cookie = signIn.Headers.GetValues("Set-Cookie").Single(value => value.StartsWith("__Host-platform-session=", StringComparison.Ordinal));
        cookie.ShouldContain("secure", Case.Insensitive);
        cookie.ShouldContain("httponly", Case.Insensitive);
        cookie.ShouldContain("samesite=strict", Case.Insensitive);
        cookie.ShouldContain("path=/", Case.Insensitive);
        cookie.ShouldNotContain("domain=", Case.Insensitive);
        signIn.Headers.GetValues("Set-Cookie").ShouldContain(value => value.StartsWith(CsrfDefences.ReadableCookieName + "=;", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Confirming_an_authenticator_gives_10_recovery_codes_once_and_a_full_session()
    {
        using var browser = PlatformRows.Browser(_api);
        using var signIn = await PlatformRows.SignInAsync(browser, _email, _password);

        using var setup = await browser.PostAsync("/api/platform/auth/mfa/authenticator/setup", null, TestContext.Current.CancellationToken);
        var key = (await ReadAsync(setup)).GetProperty("sharedKey").GetString()!;
        using var confirm = await browser.PostAsJsonAsync(
            "/api/platform/auth/mfa/authenticator/confirm", new { code = SignInRows.CodeFor(key, _time.GetUtcNow()) }, TestContext.Current.CancellationToken);
        var codes = (await ReadAsync(confirm)).GetProperty("recoveryCodes").EnumerateArray().Select(code => code.GetString()!).ToList();
        var session = await SessionAsync(browser);
        using var tenants = await browser.GetAsync("/api/platform/tenants", TestContext.Current.CancellationToken);
        using var again = await browser.PostAsync("/api/platform/auth/mfa/authenticator/setup", null, TestContext.Current.CancellationToken);

        setup.StatusCode.ShouldBe(HttpStatusCode.OK);
        confirm.StatusCode.ShouldBe(HttpStatusCode.OK);
        codes.Count.ShouldBe(10);
        session.GetProperty("mfaSetupRequired").GetBoolean().ShouldBeFalse();
        session.GetProperty("isDemo").GetBoolean().ShouldBeFalse();
        tenants.StatusCode.ShouldBe(HttpStatusCode.OK);
        await ProblemResponse.ShouldBeAsync(again, HttpStatusCode.Conflict, ErrorCatalogue.MfaAuthenticatorOn.Code);
    }

    [Fact]
    public async Task A_wrong_code_does_not_turn_the_authenticator_on()
    {
        using var browser = PlatformRows.Browser(_api);
        using var signIn = await PlatformRows.SignInAsync(browser, _email, _password);
        using var setup = await browser.PostAsync("/api/platform/auth/mfa/authenticator/setup", null, TestContext.Current.CancellationToken);
        var key = (await ReadAsync(setup)).GetProperty("sharedKey").GetString()!;

        using var confirm = await browser.PostAsJsonAsync(
            "/api/platform/auth/mfa/authenticator/confirm", new { code = SignInRows.WrongCodeFor(key, _time.GetUtcNow()) }, TestContext.Current.CancellationToken);

        await ProblemResponse.ShouldBeAsync(confirm, HttpStatusCode.BadRequest, ErrorCatalogue.MfaCodeInvalid.Code);
        (await SessionAsync(browser)).GetProperty("mfaSetupRequired").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task With_MFA_the_password_waits_for_an_authenticator_code()
    {
        var (key, _) = await PlatformRows.AddMfaAsync(sql, _userId);
        using var browser = PlatformRows.Browser(_api);

        using var password = await PlatformRows.SignInAsync(browser, _email, _password);
        using var early = await browser.GetAsync("/api/platform/auth/session", TestContext.Current.CancellationToken);
        using var second = await PlatformRows.SecondFactorAsync(browser, new { code = SignInRows.CodeFor(key, _time.GetUtcNow()) });
        using var tenants = await browser.GetAsync("/api/platform/tenants", TestContext.Current.CancellationToken);

        password.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        (await ReadAsync(password)).GetProperty("methods").EnumerateArray().Select(method => method.GetString()).ShouldBe(["authenticator", "recoveryCode"]);
        early.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        second.StatusCode.ShouldBe(HttpStatusCode.OK);
        tenants.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_recovery_code_finishes_sign_in_once()
    {
        var (_, codes) = await PlatformRows.AddMfaAsync(sql, _userId);
        using var first = PlatformRows.Browser(_api);
        using var second = PlatformRows.Browser(_api);

        using var firstPassword = await PlatformRows.SignInAsync(first, _email, _password);
        using var used = await PlatformRows.SecondFactorAsync(first, new { recoveryCode = codes[0] });
        using var secondPassword = await PlatformRows.SignInAsync(second, _email, _password);
        using var reused = await PlatformRows.SecondFactorAsync(second, new { recoveryCode = codes[0] });

        used.StatusCode.ShouldBe(HttpStatusCode.OK);
        await ProblemResponse.ShouldBeAsync(reused, HttpStatusCode.Unauthorized, ErrorCatalogue.SecondFactorFailed.Code);
    }

    [Fact]
    public async Task A_wrong_password_an_unknown_email_and_a_tenant_account_get_the_same_answer()
    {
        var tenantEmail = SignInRows.NewEmail("tenant");
        var tenantPassword = SignInRows.NewPassword();
        await SignInRows.AddAccountAsync(sql, tenantEmail, tenantPassword);
        using var browser = PlatformRows.Browser(_api);

        using var wrong = await PlatformRows.SignInAsync(browser, _email, SignInRows.NewPassword());
        using var unknown = await PlatformRows.SignInAsync(browser, SignInRows.NewEmail("nobody"), _password);
        using var tenantAccount = await PlatformRows.SignInAsync(browser, tenantEmail, tenantPassword);

        foreach (var response in new[] { wrong, unknown, tenantAccount })
        {
            await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.Unauthorized, ErrorCatalogue.SignInFailed.Code);
        }
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account()
    {
        using var browser = PlatformRows.Browser(_api);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var wrong = await PlatformRows.SignInAsync(browser, _email, SignInRows.NewPassword());
        }

        using var right = await PlatformRows.SignInAsync(browser, _email, _password);

        await ProblemResponse.ShouldBeAsync(right, HttpStatusCode.Unauthorized, ErrorCatalogue.SignInFailed.Code);
        (await PlatformRows.LockoutAsync(sql, _userId)).LockoutEnd.ShouldNotBeNull();
    }

    [Fact]
    public async Task Platform_sign_in_is_not_found_on_a_tenant_host()
    {
        using var browser = SignInRows.Browser(_api, _tenantHost);

        using var response = await browser.PostAsJsonAsync(
            "/api/platform/auth/sign-in", new { email = _email, password = _password }, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_platform_cookie_is_not_a_tenant_session()
    {
        var (key, _) = await PlatformRows.AddMfaAsync(sql, _userId);
        using var browser = PlatformRows.Browser(_api);
        using var password = await PlatformRows.SignInAsync(browser, _email, _password);
        using var second = await PlatformRows.SecondFactorAsync(browser, new { code = SignInRows.CodeFor(key, _time.GetUtcNow()) });
        var cookie = SignInRows.Cookie(second, "__Host-platform-session");
        using var tenant = _api.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri($"https://{_tenantHost}") });
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/sessions");
        request.Headers.Add("Cookie", cookie);

        using var response = await tenant.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_write_without_the_admin_host_token_is_refused()
    {
        using var browser = _api.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri($"https://{PlatformRows.AdminHost}") });
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/platform/auth/sign-in")
        {
            Content = JsonContent.Create(new { email = _email, password = _password }),
        };
        request.Headers.Add("Sec-Fetch-Site", "same-origin");

        using var response = await browser.SendAsync(request, TestContext.Current.CancellationToken);

        await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.Forbidden, ErrorCatalogue.CsrfTokenInvalid.Code);
    }

    [Fact]
    public async Task Thirty_minutes_without_a_request_end_the_session()
    {
        var (key, _) = await PlatformRows.AddMfaAsync(sql, _userId);
        using var browser = PlatformRows.Browser(_api);
        await PlatformRows.SignedInAsync(browser, _email, _password, SignInRows.CodeFor(key, _time.GetUtcNow()));

        _time.Advance(TimeSpan.FromMinutes(29));
        using var active = await browser.GetAsync("/api/platform/auth/session", TestContext.Current.CancellationToken);
        _time.Advance(TimeSpan.FromMinutes(31));
        using var idle = await browser.GetAsync("/api/platform/auth/session", TestContext.Current.CancellationToken);

        active.StatusCode.ShouldBe(HttpStatusCode.OK);
        idle.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_session_ends_8_hours_after_sign_in_however_active_it_stays()
    {
        var (key, _) = await PlatformRows.AddMfaAsync(sql, _userId);
        using var browser = PlatformRows.Browser(_api);
        await PlatformRows.SignedInAsync(browser, _email, _password, SignInRows.CodeFor(key, _time.GetUtcNow()));

        for (var elapsed = TimeSpan.Zero; elapsed < TimeSpan.FromHours(8) - TimeSpan.FromMinutes(20); elapsed += TimeSpan.FromMinutes(20))
        {
            _time.Advance(TimeSpan.FromMinutes(20));
            using var active = await browser.GetAsync("/api/platform/auth/session", TestContext.Current.CancellationToken);
            active.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        _time.Advance(TimeSpan.FromMinutes(20));
        using var ended = await browser.GetAsync("/api/platform/auth/session", TestContext.Current.CancellationToken);

        ended.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Signing_out_ends_this_session_at_once_and_the_accounts_other_sessions_within_5_minutes()
    {
        var (key, _) = await PlatformRows.AddMfaAsync(sql, _userId);
        using var leaving = PlatformRows.Browser(_api);
        using var other = PlatformRows.Browser(_api);
        await PlatformRows.SignedInAsync(leaving, _email, _password, SignInRows.CodeFor(key, _time.GetUtcNow()));
        _time.Advance(TimeSpan.FromSeconds(30));
        await PlatformRows.SignedInAsync(other, _email, _password, SignInRows.CodeFor(key, _time.GetUtcNow()));

        using var signOut = await leaving.PostAsync("/api/platform/auth/sign-out", null, TestContext.Current.CancellationToken);
        using var afterSignOut = await leaving.GetAsync("/api/platform/auth/session", TestContext.Current.CancellationToken);
        _time.Advance(TimeSpan.FromMinutes(5));
        using var otherLater = await other.GetAsync("/api/platform/auth/session", TestContext.Current.CancellationToken);

        signOut.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        signOut.Headers.GetValues("Set-Cookie").ShouldContain(value => value.StartsWith(CsrfDefences.ReadableCookieName + "=;", StringComparison.Ordinal));
        afterSignOut.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        otherLater.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private static async Task<JsonElement> SessionAsync(HttpClient browser)
    {
        using var response = await browser.GetAsync("/api/platform/auth/session", TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await ReadAsync(response);
    }

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
}
