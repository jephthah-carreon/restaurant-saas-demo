using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Api.Auth;
using Demo.Api.Security;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.Sql;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.Auth;

/// <summary>
/// Signing in to an account with MFA: the password step answers 202 and starts no session; an authenticator code or a
/// recovery code within 5 minutes, on the same host, completes the sign-in.
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class SecondFactorSignInTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    private readonly string _hostA = $"a-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _hostB = $"b-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private WebApplicationFactory<Program> _api = null!;
    private Guid _tenantA;
    private Guid _tenantB;
    private string _email = string.Empty;
    private Guid _userId;
    private Guid _membershipId;
    private string _key = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _api = sql.Api.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(_time)));
        _tenantA = await TenantRows.AddPlacedTenantAsync(sql, "mfa-a");
        _tenantB = await TenantRows.AddPlacedTenantAsync(sql, "mfa-b");
        await TenantRows.AddHostAsync(sql, _tenantA, _hostA);
        await TenantRows.AddHostAsync(sql, _tenantB, _hostB);
        _email = SignInRows.NewEmail("mfa");
        _userId = await SignInRows.AddAccountAsync(sql, _email, _password);
        _membershipId = await SignInRows.AddMemberAsync(sql, _tenantA, _userId);
        await SignInRows.AddMemberAsync(sql, _tenantB, _userId);
        _key = await SignInRows.AddAuthenticatorAsync(sql, _userId);
    }

    public async ValueTask DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task The_password_step_asks_for_a_second_factor_and_starts_no_session()
    {
        await SignInRows.AddRecoveryCodesAsync(sql, _userId);
        using var browser = SignInRows.Browser(_api, _hostA);

        using var response = await SignInRows.SignInAsync(browser, _email, _password);

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        body.GetProperty("methods").EnumerateArray().Select(method => method.GetString())
            .ShouldBe(["authenticator", "recoveryCode"]);
        var cookies = response.Headers.GetValues("Set-Cookie").ToList();
        cookies.ShouldNotContain(cookie => cookie.StartsWith("__Host-session=", StringComparison.Ordinal));
        var pending = cookies.Single(cookie => cookie.StartsWith("__Host-two-factor=", StringComparison.Ordinal)).ToLowerInvariant();
        pending.ShouldContain("; httponly");
        pending.ShouldContain("; secure");
        pending.ShouldContain("; samesite=strict");
        pending.ShouldContain("; path=/");
        pending.ShouldNotContain("domain=");
        pending.ShouldNotContain("expires=");
        (await SignInRows.SessionRowsAsync(sql)).ShouldBeEmpty();
        (await SignInRows.ListSessionsAsync(browser)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task An_authenticator_code_completes_the_sign_in()
    {
        using var browser = await PasswordStepAsync(_hostA);

        using var response = await SignInRows.SecondFactorAsync(browser, new { code = Code() });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<SignInBody>(TestContext.Current.CancellationToken);
        var row = (await SignInRows.SessionRowsAsync(sql)).ShouldHaveSingleItem();
        row.Id.ShouldBe(body!.SessionId);
        row.MembershipId.ShouldBe(_membershipId);
        var cookies = response.Headers.GetValues("Set-Cookie").ToList();
        cookies.ShouldContain(cookie => cookie.StartsWith("__Host-session=", StringComparison.Ordinal));
        cookies.ShouldContain(cookie => cookie.StartsWith("__Host-two-factor=;", StringComparison.Ordinal));
        cookies.ShouldContain(cookie => cookie.StartsWith("__Host-XSRF-TOKEN=;", StringComparison.Ordinal));
        (await SignInRows.ListSessionsAsync(browser)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_recovery_code_completes_the_sign_in_once()
    {
        var code = (await SignInRows.AddRecoveryCodesAsync(sql, _userId))[0];
        using (var first = await PasswordStepAsync(_hostA))
        using (var response = await SignInRows.SecondFactorAsync(first, new { recoveryCode = code }))
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        using var second = await PasswordStepAsync(_hostA);
        using var again = await SignInRows.SecondFactorAsync(second, new { recoveryCode = code });

        await ShouldBeSecondFactorFailureAsync(again);
    }

    [Fact]
    public async Task An_authenticator_code_works_once()
    {
        var code = Code();
        using (var first = await PasswordStepAsync(_hostA))
        using (var response = await SignInRows.SecondFactorAsync(first, new { code }))
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        using var second = await PasswordStepAsync(_hostA);
        using var again = await SignInRows.SecondFactorAsync(second, new { code });

        await ShouldBeSecondFactorFailureAsync(again);
    }

    [Fact]
    public async Task The_same_code_sent_twice_at_once_signs_in_only_one_browser()
    {
        var code = Code();
        using var first = await PasswordStepAsync(_hostA);
        using var second = await PasswordStepAsync(_hostA);

        var responses = await Task.WhenAll(
            SignInRows.SecondFactorAsync(first, new { code }), SignInRows.SecondFactorAsync(second, new { code }));

        responses.Count(response => response.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        responses.Count(response => response.StatusCode == HttpStatusCode.Unauthorized).ShouldBe(1);
        (await SignInRows.SessionRowsAsync(sql)).Count.ShouldBe(1);
        foreach (var response in responses)
        {
            response.Dispose();
        }
    }

    [Fact]
    public async Task A_wrong_code_fails_with_the_generic_answer()
    {
        using var browser = await PasswordStepAsync(_hostA);

        using var response = await SignInRows.SecondFactorAsync(browser, new { code = WrongCode() });

        await ShouldBeSecondFactorFailureAsync(response);
        (await SignInRows.LockoutAsync(sql, _userId)).AccessFailedCount.ShouldBe(1);
    }

    [Fact]
    public async Task Wrong_codes_sent_at_once_get_five_checks_before_the_lockout()
    {
        using var browser = await PasswordStepAsync(_hostA);

        var responses = await Task.WhenAll(Enumerable.Range(0, 7)
            .Select(_ => SignInRows.SecondFactorAsync(browser, new { code = WrongCode() })));

        responses.ShouldAllBe(response => response.StatusCode == HttpStatusCode.Unauthorized);
        var (lockoutEnd, failures) = await SignInRows.LockoutAsync(sql, _userId);
        lockoutEnd.ShouldNotBeNull();
        failures.ShouldBe(0);
        foreach (var response in responses)
        {
            response.Dispose();
        }
    }

    [Fact]
    public async Task The_second_step_without_the_password_step_fails()
    {
        using var browser = SignInRows.Browser(_api, _hostA);

        using var response = await SignInRows.SecondFactorAsync(browser, new { code = Code() });

        await ShouldBeSecondFactorFailureAsync(response);
    }

    [Fact]
    public async Task The_password_step_expires_after_5_minutes()
    {
        using var browser = await PasswordStepAsync(_hostA);
        _time.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1));

        using var response = await SignInRows.SecondFactorAsync(browser, new { code = Code() });

        await ShouldBeSecondFactorFailureAsync(response);
    }

    [Fact]
    public async Task The_password_step_of_one_tenant_host_does_not_sign_in_on_another()
    {
        using var onA = SignInRows.Browser(_api, _hostA);
        using var step = await SignInRows.SignInAsync(onA, _email, _password);
        step.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        using var onB = SignInRows.Browser(_api, _hostB);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/sign-in/second-factor")
        {
            Content = JsonContent.Create(new { code = Code() }),
        };
        request.Headers.Add("Cookie", SignInRows.Cookie(step, "__Host-two-factor"));
        using var backOnA = SignInRows.Browser(_api, _hostA);
        using var control = new HttpRequestMessage(HttpMethod.Post, "/api/auth/sign-in/second-factor")
        {
            Content = JsonContent.Create(new { code = Code() }),
        };
        control.Headers.Add("Cookie", SignInRows.Cookie(step, "__Host-two-factor"));

        using var response = await onB.SendAsync(request, TestContext.Current.CancellationToken);
        var sessionsAfterB = await SignInRows.SessionRowsAsync(sql);
        using var controlResponse = await backOnA.SendAsync(control, TestContext.Current.CancellationToken);

        await ShouldBeSecondFactorFailureAsync(response);
        sessionsAfterB.ShouldBeEmpty();
        controlResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_cross_site_second_step_is_refused()
    {
        using var browser = await PasswordStepAsync(_hostA);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/sign-in/second-factor")
        {
            Content = JsonContent.Create(new { code = Code() }),
        };
        request.Options.Set(BrowserAppHandler.AsIs, true);
        request.Headers.Add("Sec-Fetch-Site", "cross-site");

        using var response = await browser.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await response.ReadProblemAsync()).GetProperty("code").GetString().ShouldBe(CsrfDefences.OriginRefusedCode);
        (await SignInRows.SessionRowsAsync(sql)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_password_change_between_the_steps_ends_the_sign_in()
    {
        using var browser = await PasswordStepAsync(_hostA);
        await SignInRows.UpdateSecurityStampAsync(sql, _userId);

        using var response = await SignInRows.SecondFactorAsync(browser, new { code = Code() });

        await ShouldBeSecondFactorFailureAsync(response);
    }

    [Fact]
    public async Task Removal_from_the_restaurant_between_the_steps_ends_the_sign_in()
    {
        using var browser = await PasswordStepAsync(_hostA);
        await SignInRows.ArchiveMemberAsync(sql, _tenantA, _membershipId);

        using var response = await SignInRows.SecondFactorAsync(browser, new { code = Code() });

        await ShouldBeSecondFactorFailureAsync(response);
    }

    [Theory]
    [InlineData("both")]
    [InlineData("neither")]
    [InlineData("long code")]
    public async Task The_second_step_needs_exactly_one_kind_of_code(string shape)
    {
        using var browser = await PasswordStepAsync(_hostA);
        object body = shape switch
        {
            "both" => new { code = Code(), recoveryCode = "ABCDE-12345" },
            "neither" => new { },
            _ => new { code = "1234567" },
        };

        using var response = await SignInRows.SecondFactorAsync(browser, body);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    private async Task<HttpClient> PasswordStepAsync(string host)
    {
        var browser = SignInRows.Browser(_api, host);
        using var response = await SignInRows.SignInAsync(browser, _email, _password);
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        return browser;
    }

    private string Code() => SignInRows.CodeFor(_key, _time.GetUtcNow());

    private string WrongCode() => SignInRows.WrongCodeFor(_key, _time.GetUtcNow());

    private static async Task ShouldBeSecondFactorFailureAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var problem = await response.ReadProblemAsync();
        problem.GetProperty("code").GetString().ShouldBe(AuthEndpoints.SecondFactorFailedCode);
        problem.GetProperty("detail").GetString()
            .ShouldBe("The code is incorrect or has expired, or the sign-in timed out. Sign in again if it keeps failing.");
        response.Headers.TryGetValues("Set-Cookie", out var cookies).ShouldBeFalse(string.Join(" | ", cookies ?? []));
    }
}
