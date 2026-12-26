using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Errors;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.Auth;

/// <summary>
/// "Your MFA" for an authenticator app and recovery codes: a secret stays pending until a code from it is confirmed,
/// the first method brings 10 recovery codes, and adding or removing a method ends the account's other sessions.
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class AuthenticatorMfaTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    private readonly string _host = $"a-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private WebApplicationFactory<Program> _api = null!;
    private Guid _tenant;
    private string _email = string.Empty;
    private Guid _userId;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _api = sql.Api.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(_time)));
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "mfa-a");
        await TenantRows.AddHostAsync(sql, _tenant, _host);
        _email = SignInRows.NewEmail("mfa");
        _userId = await SignInRows.AddAccountAsync(sql, _email, _password);
        await SignInRows.AddMemberAsync(sql, _tenant, _userId);
    }

    public async ValueTask DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task Confirming_a_code_from_the_new_secret_turns_the_authenticator_on_and_returns_10_codes_once()
    {
        using var browser = await SignedInBrowserAsync();

        using var setup = await browser.PostAsync("/api/auth/mfa/authenticator/setup", null, TestContext.Current.CancellationToken);
        var secret = await ReadAsync(setup);
        var key = secret.GetProperty("sharedKey").GetString()!;
        using var confirm = await ConfirmAsync(browser, SignInRows.CodeFor(key, _time.GetUtcNow()));
        var codes = (await ReadAsync(confirm)).GetProperty("recoveryCodes").EnumerateArray().Select(code => code.GetString()!).ToList();
        var status = await StatusAsync(browser);

        setup.StatusCode.ShouldBe(HttpStatusCode.OK);
        key.ShouldMatch("^([a-z2-7]{4} )+[a-z2-7]{1,4}$");
        secret.GetProperty("authenticatorUri").GetString().ShouldBe(
            $"otpauth://totp/Restaurant%20Demo:{Uri.EscapeDataString(_email)}?secret={key.Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant()}&issuer=Restaurant%20Demo&digits=6");
        confirm.StatusCode.ShouldBe(HttpStatusCode.OK);
        codes.Count.ShouldBe(10);
        codes.ShouldAllBe(code => code.Length == 11);
        status.GetProperty("authenticator").GetBoolean().ShouldBeTrue();
        status.GetProperty("recoveryCodesLeft").GetInt32().ShouldBe(10);
        status.GetProperty("passkeys").GetArrayLength().ShouldBe(0);
        status.GetProperty("requiredByTenant").GetBoolean().ShouldBeFalse();
        (await SignInRows.TwoFactorEnabledAsync(sql, _userId)).ShouldBeTrue();
    }

    [Fact]
    public async Task The_new_authenticator_and_its_codes_work_at_the_next_sign_in()
    {
        using var browser = await SignedInBrowserAsync();
        var key = await TurnOnAuthenticatorAsync(browser);
        _time.Advance(TimeSpan.FromSeconds(30));
        using var other = SignInRows.Browser(_api, _host);

        using var password = await SignInRows.SignInAsync(other, _email, _password);
        using var second = await SignInRows.SecondFactorAsync(other, new { code = SignInRows.CodeFor(key, _time.GetUtcNow()) });

        password.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        second.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_confirming_code_cannot_be_used_again_to_sign_in()
    {
        using var browser = await SignedInBrowserAsync();
        var key = await PendingKeyAsync(browser);
        var code = SignInRows.CodeFor(key, _time.GetUtcNow());
        (await ConfirmAsync(browser, code)).StatusCode.ShouldBe(HttpStatusCode.OK);
        using var other = SignInRows.Browser(_api, _host);

        (await SignInRows.SignInAsync(other, _email, _password)).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        using var second = await SignInRows.SecondFactorAsync(other, new { code });

        second.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_pending_secret_is_not_active_and_signing_in_still_needs_no_second_factor()
    {
        using var browser = await SignedInBrowserAsync();
        await PendingKeyAsync(browser);
        using var other = SignInRows.Browser(_api, _host);

        using var response = await SignInRows.SignInAsync(other, _email, _password);
        var status = await StatusAsync(browser);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        status.GetProperty("authenticator").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Setting_up_again_replaces_the_pending_secret()
    {
        using var browser = await SignedInBrowserAsync();
        var first = await PendingKeyAsync(browser);
        var second = await PendingKeyAsync(browser);

        using var withFirst = await ConfirmAsync(browser, SignInRows.CodeFor(first, _time.GetUtcNow()));
        using var withSecond = await ConfirmAsync(browser, SignInRows.CodeFor(second, _time.GetUtcNow()));

        second.ShouldNotBe(first);
        await ShouldBeProblemAsync(withFirst, HttpStatusCode.BadRequest, "mfa.code_invalid");
        withSecond.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Setting_up_while_an_authenticator_is_on_is_refused()
    {
        using var browser = await SignedInBrowserAsync();
        await TurnOnAuthenticatorAsync(browser);

        using var response = await browser.PostAsync("/api/auth/mfa/authenticator/setup", null, TestContext.Current.CancellationToken);

        await ShouldBeProblemAsync(response, HttpStatusCode.Conflict, "mfa.authenticator_on");
    }

    [Theory]
    [InlineData("no setup")]
    [InlineData("wrong code")]
    [InlineData("expired code")]
    public async Task A_code_that_does_not_match_a_pending_secret_is_refused_and_changes_nothing(string kind)
    {
        using var browser = await SignedInBrowserAsync();
        var code = "123456";
        if (kind != "no setup")
        {
            var key = await PendingKeyAsync(browser);
            var right = SignInRows.CodeFor(key, _time.GetUtcNow());
            code = kind == "wrong code" ? (right == "000000" ? "000001" : "000000") : SignInRows.CodeFor(key, _time.GetUtcNow().AddMinutes(-2));
        }

        using var response = await ConfirmAsync(browser, code);

        await ShouldBeProblemAsync(response, HttpStatusCode.BadRequest, "mfa.code_invalid");
        (await StatusAsync(browser)).GetProperty("authenticator").GetBoolean().ShouldBeFalse();
        (await SignInRows.TwoFactorEnabledAsync(sql, _userId)).ShouldBeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("1234567")]
    public async Task A_confirm_without_a_six_digit_code_is_a_validation_problem(string code)
    {
        using var browser = await SignedInBrowserAsync();

        using var response = await ConfirmAsync(browser, code);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Turning_the_authenticator_off_ends_mfa_and_voids_the_recovery_codes()
    {
        using var browser = await SignedInBrowserAsync();
        await TurnOnAuthenticatorAsync(browser);

        using var response = await browser.DeleteAsync("/api/auth/mfa/authenticator", TestContext.Current.CancellationToken);
        var status = await StatusAsync(browser);
        using var other = SignInRows.Browser(_api, _host);
        using var signIn = await SignInRows.SignInAsync(other, _email, _password);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        status.GetProperty("authenticator").GetBoolean().ShouldBeFalse();
        status.GetProperty("recoveryCodesLeft").GetInt32().ShouldBe(0);
        (await SignInRows.TwoFactorEnabledAsync(sql, _userId)).ShouldBeFalse();
        signIn.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_last_method_cannot_be_removed_while_the_restaurant_requires_mfa()
    {
        using var browser = await SignedInBrowserAsync();
        await TurnOnAuthenticatorAsync(browser);
        await SignInRows.RequireStaffMfaAsync(sql, _tenant, required: true);

        using var response = await browser.DeleteAsync("/api/auth/mfa/authenticator", TestContext.Current.CancellationToken);
        var status = await StatusAsync(browser);

        await ShouldBeProblemAsync(response, HttpStatusCode.Conflict, "mfa.required_by_tenant");
        status.GetProperty("authenticator").GetBoolean().ShouldBeTrue();
        status.GetProperty("requiredByTenant").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task Turning_off_an_authenticator_that_is_not_on_changes_nothing()
    {
        using var browser = await SignedInBrowserAsync();
        using var phone = await SignedInBrowserAsync();

        using var response = await browser.DeleteAsync("/api/auth/mfa/authenticator", TestContext.Current.CancellationToken);
        _time.Advance(TimeSpan.FromMinutes(6));

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await SignInRows.ListSessionsAsync(phone)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task New_recovery_codes_void_the_old_ones()
    {
        using var browser = await SignedInBrowserAsync();
        var key = await TurnOnAuthenticatorAsync(browser);
        var old = await SignInRows.AddRecoveryCodesAsync(sql, _userId);

        using var response = await browser.PostAsync("/api/auth/mfa/recovery-codes", null, TestContext.Current.CancellationToken);
        var codes = (await ReadAsync(response)).GetProperty("recoveryCodes").EnumerateArray().Select(code => code.GetString()!).ToList();
        using var other = SignInRows.Browser(_api, _host);
        (await SignInRows.SignInAsync(other, _email, _password)).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        using var withOld = await SignInRows.SecondFactorAsync(other, new { recoveryCode = old[0] });
        using var withNew = await SignInRows.SecondFactorAsync(other, new { recoveryCode = codes[0] });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        codes.Count.ShouldBe(10);
        codes.ShouldNotContain(old[0]);
        withOld.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        withNew.StatusCode.ShouldBe(HttpStatusCode.OK);
        key.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task New_recovery_codes_need_mfa_on()
    {
        using var browser = await SignedInBrowserAsync();

        using var response = await browser.PostAsync("/api/auth/mfa/recovery-codes", null, TestContext.Current.CancellationToken);

        await ShouldBeProblemAsync(response, HttpStatusCode.Conflict, "mfa.off");
    }

    [Fact]
    public async Task Adding_and_removing_a_method_keeps_this_session_and_ends_the_others_within_5_minutes()
    {
        using var browser = await SignedInBrowserAsync();
        using var phone = await SignedInBrowserAsync();

        await TurnOnAuthenticatorAsync(browser);
        var thisAtOnce = (await SignInRows.ListSessionsAsync(browser)).StatusCode;
        var phoneAtOnce = (await SignInRows.ListSessionsAsync(phone)).StatusCode;
        _time.Advance(TimeSpan.FromMinutes(6));
        var thisLater = (await SignInRows.ListSessionsAsync(browser)).StatusCode;
        var phoneLater = (await SignInRows.ListSessionsAsync(phone)).StatusCode;

        thisAtOnce.ShouldBe(HttpStatusCode.OK);
        phoneAtOnce.ShouldBe(HttpStatusCode.OK);
        thisLater.ShouldBe(HttpStatusCode.OK);
        phoneLater.ShouldBe(HttpStatusCode.Unauthorized);

        using var laptop = SignInRows.Browser(_api, _host);
        (await SignInRows.SignInAsync(laptop, _email, _password)).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        (await SignInRows.SecondFactorAsync(laptop, new { recoveryCode = (await SignInRows.AddRecoveryCodesAsync(sql, _userId))[0] }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        (await browser.DeleteAsync("/api/auth/mfa/authenticator", TestContext.Current.CancellationToken)).StatusCode
            .ShouldBe(HttpStatusCode.NoContent);
        _time.Advance(TimeSpan.FromMinutes(6));

        (await SignInRows.ListSessionsAsync(browser)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await SignInRows.ListSessionsAsync(laptop)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Each_change_of_a_method_or_the_recovery_codes_is_in_the_restaurants_audit_log()
    {
        using var browser = await SignedInBrowserAsync();

        await TurnOnAuthenticatorAsync(browser);
        (await browser.PostAsync("/api/auth/mfa/recovery-codes", null, TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await browser.DeleteAsync("/api/auth/mfa/authenticator", TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await SignInRows.AuditedAsync(sql, _tenant, "account."))
            .ShouldBe(["account.mfa_method_added", "account.recovery_codes_replaced", "account.mfa_method_removed"]);
    }

    [Fact]
    public async Task New_recovery_codes_do_not_end_other_sessions()
    {
        using var browser = await SignedInBrowserAsync();
        await TurnOnAuthenticatorAsync(browser);
        using var laptop = SignInRows.Browser(_api, _host);
        (await SignInRows.SignInAsync(laptop, _email, _password)).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        (await SignInRows.SecondFactorAsync(laptop, new { recoveryCode = (await SignInRows.AddRecoveryCodesAsync(sql, _userId))[0] }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        (await browser.PostAsync("/api/auth/mfa/recovery-codes", null, TestContext.Current.CancellationToken)).StatusCode
            .ShouldBe(HttpStatusCode.OK);
        _time.Advance(TimeSpan.FromMinutes(6));

        (await SignInRows.ListSessionsAsync(laptop)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("POST", "/api/auth/mfa/authenticator/setup")]
    [InlineData("POST", "/api/auth/mfa/authenticator/confirm")]
    [InlineData("DELETE", "/api/auth/mfa/authenticator")]
    [InlineData("POST", "/api/auth/mfa/recovery-codes")]
    public async Task A_demo_persona_cannot_change_mfa(string method, string path)
    {
        using var browser = await SignedInBrowserAsync();
        await SignInRows.MakeDemoPersonaAsync(sql, _userId);

        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (path.EndsWith("/confirm", StringComparison.Ordinal))
        {
            request.Content = JsonContent.Create(new { code = "123456" });
        }

        using var response = await browser.SendAsync(request, TestContext.Current.CancellationToken);

        await ShouldBeProblemAsync(response, HttpStatusCode.Forbidden, "mfa.demo_persona");
        (await SignInRows.TwoFactorEnabledAsync(sql, _userId)).ShouldBeFalse();
    }

    [Theory]
    [InlineData("POST", "/api/auth/mfa/authenticator/setup")]
    [InlineData("POST", "/api/auth/mfa/authenticator/confirm")]
    [InlineData("DELETE", "/api/auth/mfa/authenticator")]
    [InlineData("POST", "/api/auth/mfa/recovery-codes")]
    public async Task A_cross_site_mfa_write_is_refused(string method, string path)
    {
        using var browser = await SignedInBrowserAsync();
        using var request = new HttpRequestMessage(new HttpMethod(method), path)
        {
            Content = JsonContent.Create(new { code = "123456" }),
        };
        request.Options.Set(BrowserAppHandler.AsIs, true);
        request.Headers.Add("Sec-Fetch-Site", "cross-site");

        using var response = await browser.SendAsync(request, TestContext.Current.CancellationToken);

        await ShouldBeProblemAsync(response, HttpStatusCode.Forbidden, ErrorCatalogue.CsrfOriginRefused.Code);
    }

    [Theory]
    [InlineData("GET", "/api/auth/mfa")]
    [InlineData("POST", "/api/auth/mfa/authenticator/setup")]
    [InlineData("POST", "/api/auth/mfa/recovery-codes")]
    public async Task Mfa_endpoints_need_a_session(string method, string path)
    {
        using var browser = SignInRows.Browser(_api, _host);

        using var response = await browser.SendAsync(new HttpRequestMessage(new HttpMethod(method), path), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Secrets_and_status_are_never_cached()
    {
        using var browser = await SignedInBrowserAsync();

        using var status = await browser.GetAsync("/api/auth/mfa", TestContext.Current.CancellationToken);
        using var setup = await browser.PostAsync("/api/auth/mfa/authenticator/setup", null, TestContext.Current.CancellationToken);
        var key = (await ReadAsync(setup)).GetProperty("sharedKey").GetString()!;
        using var confirm = await ConfirmAsync(browser, SignInRows.CodeFor(key, _time.GetUtcNow()));
        using var codes = await browser.PostAsync("/api/auth/mfa/recovery-codes", null, TestContext.Current.CancellationToken);

        foreach (var response in new[] { status, setup, confirm, codes })
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        }
    }

    private async Task<HttpClient> SignedInBrowserAsync()
    {
        var browser = SignInRows.Browser(_api, _host);
        await SignInRows.SignedInAsync(browser, _email, _password);
        return browser;
    }

    private static async Task<string> PendingKeyAsync(HttpClient browser)
    {
        using var setup = await browser.PostAsync("/api/auth/mfa/authenticator/setup", null, TestContext.Current.CancellationToken);
        setup.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await ReadAsync(setup)).GetProperty("sharedKey").GetString()!;
    }

    private async Task<string> TurnOnAuthenticatorAsync(HttpClient browser)
    {
        var key = await PendingKeyAsync(browser);
        using var confirm = await ConfirmAsync(browser, SignInRows.CodeFor(key, _time.GetUtcNow()));
        confirm.StatusCode.ShouldBe(HttpStatusCode.OK);
        return key;
    }

    private static Task<HttpResponseMessage> ConfirmAsync(HttpClient browser, string code) =>
        browser.PostAsJsonAsync("/api/auth/mfa/authenticator/confirm", new { code }, TestContext.Current.CancellationToken);

    private static async Task<JsonElement> StatusAsync(HttpClient browser)
    {
        using var response = await browser.GetAsync("/api/auth/mfa", TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await ReadAsync(response);
    }

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);

    private static async Task ShouldBeProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.ShouldBe(status);
        (await ReadAsync(response)).GetProperty("code").GetString().ShouldBe(code);
    }
}
