using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Api.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Errors;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.Auth;

/// <summary>
/// Passkeys on the bare domain: added under "Your MFA" on one tenant host, they sign the account in without a password
/// on any tenant host where it is a member, and count as an MFA method.
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class PasskeyTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string RpId = "demo.localhost";

    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    private readonly string _hostA = $"a-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _hostB = $"b-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _hostC = $"c-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private readonly SoftwareAuthenticator _authenticator = new(RpId);
    private WebApplicationFactory<Program> _api = null!;
    private Guid _tenantA;
    private Guid _tenantB;
    private string _email = string.Empty;
    private Guid _userId;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _api = sql.Api.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(_time)));
        _tenantA = await TenantRows.AddPlacedTenantAsync(sql, "mfa-a");
        _tenantB = await TenantRows.AddPlacedTenantAsync(sql, "mfa-b");
        var tenantC = await TenantRows.AddPlacedTenantAsync(sql, "mfa-c");
        await TenantRows.AddHostAsync(sql, _tenantA, _hostA);
        await TenantRows.AddHostAsync(sql, _tenantB, _hostB);
        await TenantRows.AddHostAsync(sql, tenantC, _hostC);
        _email = SignInRows.NewEmail("passkey");
        _userId = await SignInRows.AddAccountAsync(sql, _email, _password);
        await SignInRows.AddMemberAsync(sql, _tenantA, _userId);
        await SignInRows.AddMemberAsync(sql, _tenantB, _userId);
    }

    public async ValueTask DisposeAsync()
    {
        _authenticator.Dispose();
        await _api.DisposeAsync();
    }

    [Fact]
    public async Task A_passkey_added_on_one_restaurant_signs_in_without_a_password_on_another()
    {
        using var browserA = await SignedInBrowserAsync(_hostA);
        using var added = await AddPasskeyAsync(browserA, _hostA, _authenticator, name: "Work laptop");
        var body = await ReadAsync(added);
        using var browserB = SignInRows.Browser(_api, _hostB);

        using var signIn = await PasskeySignInAsync(browserB, _hostB, _authenticator);
        var status = await StatusAsync(browserA);

        added.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.GetProperty("passkey").GetProperty("id").GetString().ShouldBe(_authenticator.Id);
        body.GetProperty("passkey").GetProperty("name").GetString().ShouldBe("Work laptop");
        body.GetProperty("recoveryCodes").GetArrayLength().ShouldBe(10);
        signIn.StatusCode.ShouldBe(HttpStatusCode.OK);
        SignInRows.SessionCookie(signIn).ShouldStartWith("__Host-session=");
        (await SignInRows.ListSessionsAsync(browserB)).StatusCode.ShouldBe(HttpStatusCode.OK);
        status.GetProperty("passkeys").EnumerateArray().Single().GetProperty("name").GetString().ShouldBe("Work laptop");
        (await SignInRows.TwoFactorEnabledAsync(sql, _userId)).ShouldBeTrue();
    }

    [Fact]
    public async Task A_passkey_without_a_name_is_called_passkey_and_a_second_one_brings_no_new_codes()
    {
        using var browser = await SignedInBrowserAsync(_hostA);
        using var second = new SoftwareAuthenticator(RpId);

        using var first = await AddPasskeyAsync(browser, _hostA, _authenticator, name: null);
        using var again = await AddPasskeyAsync(browser, _hostA, second, name: "Phone");

        (await ReadAsync(first)).GetProperty("passkey").GetProperty("name").GetString().ShouldBe("Passkey");
        (await ReadAsync(again)).GetProperty("recoveryCodes").GetArrayLength().ShouldBe(0);
        (await StatusAsync(browser)).GetProperty("recoveryCodesLeft").GetInt32().ShouldBe(10);
    }

    [Fact]
    public async Task A_password_sign_in_with_only_a_passkey_asks_for_the_second_factor_and_offers_the_passkey()
    {
        using var browser = await SignedInBrowserAsync(_hostA);
        (await AddPasskeyAsync(browser, _hostA, _authenticator, name: null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        using var other = SignInRows.Browser(_api, _hostA);

        using var response = await SignInRows.SignInAsync(other, _email, _password);

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        (await ReadAsync(response)).GetProperty("methods").EnumerateArray().Select(method => method.GetString())
            .ShouldBe(["recoveryCode", "passkey"]);
    }

    [Fact]
    public async Task A_passkey_sign_in_clears_the_failure_count()
    {
        using var browser = await SignedInBrowserAsync(_hostA);
        (await AddPasskeyAsync(browser, _hostA, _authenticator, name: null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        using var other = SignInRows.Browser(_api, _hostA);
        for (var attempt = 0; attempt < 3; attempt++)
        {
            (await SignInRows.SignInAsync(other, _email, "wrong-password")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        using var response = await PasskeySignInAsync(other, _hostA, _authenticator);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await SignInRows.LockoutAsync(sql, _userId)).ShouldBe((null, 0));
    }

    [Theory]
    [InlineData("no membership")]
    [InlineData("locked out")]
    public async Task A_valid_passkey_is_refused_where_the_account_cannot_sign_in_and_its_sign_count_is_not_kept(string kind)
    {
        using var browser = await SignedInBrowserAsync(_hostA);
        (await AddPasskeyAsync(browser, _hostA, _authenticator, name: null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var host = kind == "no membership" ? _hostC : _hostA;
        if (kind == "locked out")
        {
            await SignInRows.SetLockoutEndAsync(sql, _userId, DateTimeOffset.UtcNow.AddMinutes(10));
        }

        using var first = SignInRows.Browser(_api, host);
        using var second = SignInRows.Browser(_api, _hostA);

        using var refused = await PasskeySignInAsync(first, host, _authenticator, signCount: 10);
        await SignInRows.SetLockoutEndAsync(sql, _userId, null);
        using var later = await PasskeySignInAsync(second, _hostA, _authenticator, signCount: 2);

        await ShouldBeProblemAsync(refused, HttpStatusCode.Unauthorized, "auth.sign_in_failed");
        (refused.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies : []).ShouldNotContain(cookie => cookie.StartsWith("__Host-session=", StringComparison.Ordinal));
        later.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_used_assertion_cannot_sign_in_again()
    {
        using var browser = await SignedInBrowserAsync(_hostA);
        (await AddPasskeyAsync(browser, _hostA, _authenticator, name: null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        using var other = SignInRows.Browser(_api, _hostA);
        var options = await OptionsAsync(other, _hostA, "/api/auth/passkey/options");
        var assertion = _authenticator.Get(options, Origin(_hostA));

        using var first = await PostWithOriginAsync(other, _hostA, "/api/auth/passkey/sign-in", new { credential = assertion });
        using var replay = await PostWithOriginAsync(other, _hostA, "/api/auth/passkey/sign-in", new { credential = assertion });
        await OptionsAsync(other, _hostA, "/api/auth/passkey/options");
        using var replayWithNewChallenge = await PostWithOriginAsync(other, _hostA, "/api/auth/passkey/sign-in", new { credential = assertion });

        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldBeProblemAsync(replay, HttpStatusCode.Unauthorized, "auth.sign_in_failed");
        await ShouldBeProblemAsync(replayWithNewChallenge, HttpStatusCode.Unauthorized, "auth.sign_in_failed");
    }

    [Theory]
    [InlineData("UPDATE [identity].[User] SET LockoutEnabled = 1, LockoutEnd = '9999-12-31' WHERE Id = '{0}'")]
    [InlineData("DELETE FROM [identity].UserPasskey WHERE UserId = '{0}'")]
    public async Task A_passkey_sign_in_waits_for_a_change_to_the_account_and_sees_it(string change)
    {
        using var browser = await SignedInBrowserAsync(_hostA);
        (await AddPasskeyAsync(browser, _hostA, _authenticator, name: null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        using var other = SignInRows.Browser(_api, _hostA);
        Task<HttpResponseMessage> signIn;
        using (await _api.Services.GetRequiredService<SignInAttemptLock>().AcquireAsync(SignInAttemptLock.ForUser(_userId), TestContext.Current.CancellationToken))
        {
            signIn = PasskeySignInAsync(other, _hostA, _authenticator);
            (await Task.WhenAny(signIn, Task.Delay(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken))).ShouldNotBe(signIn);
            await using var connection = await sql.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = change.Replace("{0}", _userId.ToString(), StringComparison.Ordinal);
            (await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)).ShouldBe(1);
        }

        using var refused = await signIn;
        await ShouldBeProblemAsync(refused, HttpStatusCode.Unauthorized, "auth.sign_in_failed");
    }

    [Fact]
    public async Task An_assertion_replayed_with_its_ceremony_cookie_cannot_sign_in_again()
    {
        using var browser = await SignedInBrowserAsync(_hostA);
        (await AddPasskeyAsync(browser, _hostA, _authenticator, name: null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        using var victim = SignInRows.Browser(_api, _hostA);
        using var optionsResponse = await PostWithOriginAsync(victim, _hostA, "/api/auth/passkey/options", null);
        var ceremonyCookie = SignInRows.Cookie(optionsResponse, "__Host-two-factor");
        var keptAtZero = _authenticator.Get(await ReadAsync(optionsResponse), Origin(_hostA), signCount: 0);
        using var first = await PostWithOriginAsync(victim, _hostA, "/api/auth/passkey/sign-in", new { credential = keptAtZero });
        using var attacker = SignInRows.Browser(_api, _hostA);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/passkey/sign-in")
        {
            Content = JsonContent.Create(new { credential = keptAtZero }),
        };
        request.Headers.Add("Origin", Origin(_hostA));
        request.Headers.Add("Cookie", ceremonyCookie);

        using var replay = await attacker.SendAsync(request, TestContext.Current.CancellationToken);

        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldBeProblemAsync(replay, HttpStatusCode.Unauthorized, "auth.sign_in_failed");
        (await SignInRows.SessionRowsAsync(sql)).Count.ShouldBe(2);
    }

    [Fact]
    public async Task An_assertion_replayed_behind_a_decoy_client_data_cannot_sign_in_again()
    {
        using var browser = await SignedInBrowserAsync(_hostA);
        (await AddPasskeyAsync(browser, _hostA, _authenticator, name: null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        using var victim = SignInRows.Browser(_api, _hostA);
        using var optionsResponse = await PostWithOriginAsync(victim, _hostA, "/api/auth/passkey/options", null);
        var ceremonyCookie = SignInRows.Cookie(optionsResponse, "__Host-two-factor");
        var keptAtZero = _authenticator.Get(await ReadAsync(optionsResponse), Origin(_hostA), signCount: 0);
        using var first = await PostWithOriginAsync(victim, _hostA, "/api/auth/passkey/sign-in", new { credential = keptAtZero });
        var decoyClientData = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("{\"challenge\":\"decoy\"}"))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var response = keptAtZero.GetProperty("response").GetRawText();
        var withDecoy = keptAtZero.GetRawText().Replace(response, "{\"clientDataJSON\":\"" + decoyClientData + "\"," + response[1..], StringComparison.Ordinal)
            .Replace("\"clientDataJSON\":\"" + keptAtZero.GetProperty("response").GetProperty("clientDataJSON").GetString(), "\"ClientDataJSON\":\"" + keptAtZero.GetProperty("response").GetProperty("clientDataJSON").GetString(), StringComparison.Ordinal);
        using var attacker = SignInRows.Browser(_api, _hostA);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/passkey/sign-in")
        {
            Content = new StringContent("{\"credential\":" + withDecoy + "}", System.Text.Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("Origin", Origin(_hostA));
        request.Headers.Add("Cookie", ceremonyCookie);

        using var replay = await attacker.SendAsync(request, TestContext.Current.CancellationToken);

        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        withDecoy.ShouldContain("\"ClientDataJSON\"");
        await ShouldBeProblemAsync(replay, HttpStatusCode.Unauthorized, "auth.sign_in_failed");
    }

    [Fact]
    public async Task A_passkey_made_for_another_origin_is_refused()
    {
        using var browser = await SignedInBrowserAsync(_hostA);
        var options = await OptionsAsync(browser, _hostA, "/api/auth/mfa/passkeys/options");
        var credential = _authenticator.Create(options, Origin(_hostB));

        using var response = await PostWithOriginAsync(browser, _hostA, "/api/auth/mfa/passkeys", new { credential });

        await ShouldBeProblemAsync(response, HttpStatusCode.BadRequest, "mfa.passkey_invalid");
        (await SignInRows.TwoFactorEnabledAsync(sql, _userId)).ShouldBeFalse();
    }

    [Fact]
    public async Task A_passkey_cannot_be_added_without_fresh_options_or_twice()
    {
        using var browser = await SignedInBrowserAsync(_hostA);
        var options = await OptionsAsync(browser, _hostA, "/api/auth/mfa/passkeys/options");
        var credential = _authenticator.Create(options, Origin(_hostA));

        using var first = await PostWithOriginAsync(browser, _hostA, "/api/auth/mfa/passkeys", new { credential });
        using var withoutOptions = await PostWithOriginAsync(browser, _hostA, "/api/auth/mfa/passkeys", new { credential });
        var again = _authenticator.Create(await OptionsAsync(browser, _hostA, "/api/auth/mfa/passkeys/options"), Origin(_hostA));
        using var twice = await PostWithOriginAsync(browser, _hostA, "/api/auth/mfa/passkeys", new { credential = again });

        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldBeProblemAsync(withoutOptions, HttpStatusCode.BadRequest, "mfa.passkey_invalid");
        await ShouldBeProblemAsync(twice, HttpStatusCode.BadRequest, "mfa.passkey_invalid");
        (await StatusAsync(browser)).GetProperty("passkeys").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task Creation_options_exclude_the_accounts_passkeys_and_use_the_bare_domain()
    {
        using var browser = await SignedInBrowserAsync(_hostA);
        (await AddPasskeyAsync(browser, _hostA, _authenticator, name: null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var options = await OptionsAsync(browser, _hostA, "/api/auth/mfa/passkeys/options");

        options.GetProperty("rp").GetProperty("id").GetString().ShouldBe(RpId);
        options.GetProperty("excludeCredentials").EnumerateArray().Select(credential => credential.GetProperty("id").GetString())
            .ShouldBe([_authenticator.Id]);
    }

    [Fact]
    public async Task An_eleventh_passkey_is_refused()
    {
        using var browser = await SignedInBrowserAsync(_hostA);
        for (var count = 0; count < 10; count++)
        {
            using var authenticator = new SoftwareAuthenticator(RpId);
            (await AddPasskeyAsync(browser, _hostA, authenticator, name: null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        using var options = await PostWithOriginAsync(browser, _hostA, "/api/auth/mfa/passkeys/options", null);
        using var eleventh = await AddPasskeyAsync(browser, _hostA, _authenticator, name: null);

        await ShouldBeProblemAsync(options, HttpStatusCode.Conflict, "mfa.passkey_limit");
        await ShouldBeProblemAsync(eleventh, HttpStatusCode.Conflict, "mfa.passkey_limit");
    }

    [Fact]
    public async Task Removing_a_passkey_keeps_this_session_and_ends_the_others_within_5_minutes()
    {
        using var browser = await SignedInBrowserAsync(_hostA);
        using var second = new SoftwareAuthenticator(RpId);
        (await AddPasskeyAsync(browser, _hostA, _authenticator, name: null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await AddPasskeyAsync(browser, _hostA, second, name: null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        using var laptop = SignInRows.Browser(_api, _hostA);
        (await PasskeySignInAsync(laptop, _hostA, second)).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var response = await browser.DeleteAsync($"/api/auth/mfa/passkeys/{_authenticator.Id}", TestContext.Current.CancellationToken);
        _time.Advance(TimeSpan.FromMinutes(6));

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await SignInRows.ListSessionsAsync(browser)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await SignInRows.ListSessionsAsync(laptop)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await StatusAsync(browser)).GetProperty("passkeys").EnumerateArray().Single().GetProperty("id").GetString().ShouldBe(second.Id);
        (await SignInRows.TwoFactorEnabledAsync(sql, _userId)).ShouldBeTrue();
        using var removed = SignInRows.Browser(_api, _hostA);
        (await PasskeySignInAsync(removed, _hostA, _authenticator)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Removing_the_last_passkey_ends_mfa_and_voids_the_recovery_codes()
    {
        using var browser = await SignedInBrowserAsync(_hostA);
        (await AddPasskeyAsync(browser, _hostA, _authenticator, name: null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var response = await browser.DeleteAsync($"/api/auth/mfa/passkeys/{_authenticator.Id}", TestContext.Current.CancellationToken);
        var status = await StatusAsync(browser);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        status.GetProperty("passkeys").GetArrayLength().ShouldBe(0);
        status.GetProperty("recoveryCodesLeft").GetInt32().ShouldBe(0);
        (await SignInRows.TwoFactorEnabledAsync(sql, _userId)).ShouldBeFalse();
    }

    [Fact]
    public async Task The_last_passkey_cannot_be_removed_while_the_restaurant_requires_mfa()
    {
        using var browser = await SignedInBrowserAsync(_hostA);
        (await AddPasskeyAsync(browser, _hostA, _authenticator, name: null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        await SignInRows.RequireStaffMfaAsync(sql, _tenantA, required: true);

        using var response = await browser.DeleteAsync($"/api/auth/mfa/passkeys/{_authenticator.Id}", TestContext.Current.CancellationToken);

        await ShouldBeProblemAsync(response, HttpStatusCode.Conflict, "mfa.required_by_tenant");
        (await StatusAsync(browser)).GetProperty("passkeys").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task A_limited_session_cannot_remove_a_passkey_and_so_become_full()
    {
        await SignInRows.RequireStaffMfaAsync(sql, _tenantB, required: true);
        using var limited = await SignedInBrowserAsync(_hostB);
        using var browser = await SignedInBrowserAsync(_hostA);
        using var second = new SoftwareAuthenticator("demo.localhost");
        await SignInRows.WithTheSameStampAsync(sql, _userId, async () =>
        {
            (await AddPasskeyAsync(browser, _hostA, _authenticator, name: null)).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await AddPasskeyAsync(browser, _hostA, second, name: null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        });

        using var response = await limited.DeleteAsync($"/api/auth/mfa/passkeys/{_authenticator.Id}", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await SignInRows.ListSessionsAsync(limited)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await StatusAsync(browser)).GetProperty("passkeys").GetArrayLength().ShouldBe(2);
    }

    [Theory]
    [InlineData("another account's")]
    [InlineData("unknown")]
    [InlineData("not base64url")]
    public async Task Removing_a_passkey_that_is_not_yours_is_not_found(string kind)
    {
        using var browser = await SignedInBrowserAsync(_hostA);
        (await AddPasskeyAsync(browser, _hostA, _authenticator, name: null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var colleague = SignInRows.NewEmail("colleague");
        var colleagueId = await SignInRows.AddAccountAsync(sql, colleague, _password);
        await SignInRows.AddMemberAsync(sql, _tenantA, colleagueId);
        using var colleagueBrowser = await SignedInBrowserAsync(_hostA, colleague);
        var id = kind switch
        {
            "another account's" => _authenticator.Id,
            "unknown" => "AAAAAAAAAAAAAAAAAAAAAA",
            _ => "not*base64",
        };

        using var response = await colleagueBrowser.DeleteAsync($"/api/auth/mfa/passkeys/{id}", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await StatusAsync(browser)).GetProperty("passkeys").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task A_passkey_sign_in_works_while_the_restaurant_requires_mfa()
    {
        using var browser = await SignedInBrowserAsync(_hostA);
        (await AddPasskeyAsync(browser, _hostA, _authenticator, name: null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        await SignInRows.RequireStaffMfaAsync(sql, _tenantB, required: true);
        using var other = SignInRows.Browser(_api, _hostB);

        using var response = await PasskeySignInAsync(other, _hostB, _authenticator);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await SignInRows.ListSessionsAsync(other)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("/api/auth/mfa/passkeys/options")]
    [InlineData("/api/auth/passkey/options")]
    public async Task Passkey_options_are_never_cached(string path)
    {
        using var browser = await SignedInBrowserAsync(_hostA);

        using var response = await PostWithOriginAsync(browser, _hostA, path, null);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
    }

    [Theory]
    [InlineData("POST", "/api/auth/mfa/passkeys/options")]
    [InlineData("POST", "/api/auth/mfa/passkeys")]
    [InlineData("DELETE", "/api/auth/mfa/passkeys/AAAAAAAAAAAAAAAAAAAAAA")]
    public async Task A_demo_persona_cannot_change_passkeys(string method, string path)
    {
        using var browser = await SignedInBrowserAsync(_hostA);
        await SignInRows.MakeDemoPersonaAsync(sql, _userId);
        using var request = new HttpRequestMessage(new HttpMethod(method), path)
        {
            Content = method == "POST" ? JsonContent.Create(new { credential = new { } }) : null,
        };
        request.Headers.Add("Origin", Origin(_hostA));

        using var response = await browser.SendAsync(request, TestContext.Current.CancellationToken);

        await ShouldBeProblemAsync(response, HttpStatusCode.Forbidden, "mfa.demo_persona");
    }

    [Theory]
    [InlineData("POST", "/api/auth/mfa/passkeys/options")]
    [InlineData("POST", "/api/auth/mfa/passkeys")]
    [InlineData("DELETE", "/api/auth/mfa/passkeys/AAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("POST", "/api/auth/passkey/options")]
    [InlineData("POST", "/api/auth/passkey/sign-in")]
    public async Task A_cross_site_passkey_write_is_refused(string method, string path)
    {
        using var browser = await SignedInBrowserAsync(_hostA);
        using var request = new HttpRequestMessage(new HttpMethod(method), path)
        {
            Content = JsonContent.Create(new { credential = new { } }),
        };
        request.Options.Set(BrowserAppHandler.AsIs, true);
        request.Headers.Add("Sec-Fetch-Site", "cross-site");

        using var response = await browser.SendAsync(request, TestContext.Current.CancellationToken);

        await ShouldBeProblemAsync(response, HttpStatusCode.Forbidden, ErrorCatalogue.CsrfOriginRefused.Code);
    }

    [Fact]
    public async Task A_passkey_name_longer_than_64_characters_is_a_validation_problem()
    {
        using var browser = await SignedInBrowserAsync(_hostA);

        using var response = await AddPasskeyAsync(browser, _hostA, _authenticator, name: new string('a', 65));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await StatusAsync(browser)).GetProperty("passkeys").GetArrayLength().ShouldBe(0);
    }

    private Task<HttpClient> SignedInBrowserAsync(string host) => SignedInBrowserAsync(host, _email);

    private async Task<HttpClient> SignedInBrowserAsync(string host, string email)
    {
        var browser = SignInRows.Browser(_api, host);
        await SignInRows.SignedInAsync(browser, email, _password);
        return browser;
    }

    private static string Origin(string host) => $"https://{host}";

    private static async Task<HttpResponseMessage> AddPasskeyAsync(
        HttpClient browser, string host, SoftwareAuthenticator authenticator, string? name)
    {
        using var optionsResponse = await PostWithOriginAsync(browser, host, "/api/auth/mfa/passkeys/options", null);
        var credential = optionsResponse.IsSuccessStatusCode
            ? authenticator.Create(await ReadAsync(optionsResponse), Origin(host))
            : JsonSerializer.SerializeToElement(new { });
        return await PostWithOriginAsync(browser, host, "/api/auth/mfa/passkeys", new { credential, name });
    }

    private static async Task<HttpResponseMessage> PasskeySignInAsync(
        HttpClient browser, string host, SoftwareAuthenticator authenticator, uint? signCount = null)
    {
        var options = await OptionsAsync(browser, host, "/api/auth/passkey/options");
        return await PostWithOriginAsync(
            browser, host, "/api/auth/passkey/sign-in", new { credential = authenticator.Get(options, Origin(host), signCount) });
    }

    private static async Task<JsonElement> OptionsAsync(HttpClient browser, string host, string path)
    {
        using var response = await PostWithOriginAsync(browser, host, path, null);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await ReadAsync(response);
    }

    /// <summary>A write as the browser sends it from the page, Origin included, which the passkey checks compare.</summary>
    private static async Task<HttpResponseMessage> PostWithOriginAsync(HttpClient browser, string host, string path, object? body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = body is null ? null : JsonContent.Create(body),
        };
        request.Headers.Add("Origin", Origin(host));
        return await browser.SendAsync(request, TestContext.Current.CancellationToken);
    }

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
