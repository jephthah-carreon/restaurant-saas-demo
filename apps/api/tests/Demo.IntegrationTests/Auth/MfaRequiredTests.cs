using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.Sql;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.Auth;

/// <summary>
/// "Require MFA for all staff": a member without MFA who signs in to such a restaurant gets a limited session that can
/// only set MFA up; once a method is added the same session is a full one.
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class MfaRequiredTests(SqlServerFixture sql) : IAsyncLifetime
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

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _api = sql.Api.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(_time)));
        _tenantA = await TenantRows.AddPlacedTenantAsync(sql, "mfa-a");
        _tenantB = await TenantRows.AddPlacedTenantAsync(sql, "mfa-b");
        await TenantRows.AddHostAsync(sql, _tenantA, _hostA);
        await TenantRows.AddHostAsync(sql, _tenantB, _hostB);
        _email = SignInRows.NewEmail("staff");
        _userId = await SignInRows.AddAccountAsync(sql, _email, _password);
        await SignInRows.AddMemberAsync(sql, _tenantA, _userId);
        await SignInRows.AddMemberAsync(sql, _tenantB, _userId);
        await SignInRows.RequireStaffMfaAsync(sql, _tenantA, required: true);
    }

    public async ValueTask DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task A_member_without_mfa_gets_a_limited_session_that_becomes_full_once_an_authenticator_is_on()
    {
        using var browser = SignInRows.Browser(_api, _hostA);

        using var signIn = await SignInRows.SignInAsync(browser, _email, _password);
        using var limited = await SignInRows.ListSessionsAsync(browser);
        using var status = await browser.GetAsync("/api/auth/mfa", TestContext.Current.CancellationToken);
        var key = await AuthenticatorKeyAsync(browser);
        using var confirm = await browser.PostAsJsonAsync(
            "/api/auth/mfa/authenticator/confirm", new { code = SignInRows.CodeFor(key, _time.GetUtcNow()) }, TestContext.Current.CancellationToken);
        using var full = await SignInRows.ListSessionsAsync(browser);

        signIn.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ReadAsync(signIn)).GetProperty("mfaSetupRequired").GetBoolean().ShouldBeTrue();
        await ShouldBeMfaSetupRequiredAsync(limited);
        status.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ReadAsync(status)).GetProperty("requiredByTenant").GetBoolean().ShouldBeTrue();
        confirm.StatusCode.ShouldBe(HttpStatusCode.OK);
        full.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Without_the_setting_a_member_without_mfa_gets_a_full_session()
    {
        using var browser = SignInRows.Browser(_api, _hostB);

        using var signIn = await SignInRows.SignInAsync(browser, _email, _password);

        (await ReadAsync(signIn)).GetProperty("mfaSetupRequired").GetBoolean().ShouldBeFalse();
        (await SignInRows.ListSessionsAsync(browser)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_member_with_mfa_who_finishes_the_second_factor_gets_a_full_session()
    {
        var key = await SignInRows.AddAuthenticatorAsync(sql, _userId);
        using var browser = SignInRows.Browser(_api, _hostA);
        (await SignInRows.SignInAsync(browser, _email, _password)).StatusCode.ShouldBe(HttpStatusCode.Accepted);

        using var second = await SignInRows.SecondFactorAsync(browser, new { code = SignInRows.CodeFor(key, _time.GetUtcNow()) });

        second.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ReadAsync(second)).GetProperty("mfaSetupRequired").GetBoolean().ShouldBeFalse();
        (await SignInRows.ListSessionsAsync(browser)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_limited_session_can_still_reach_every_mfa_endpoint_and_sign_out()
    {
        using var browser = SignInRows.Browser(_api, _hostA);
        (await SignInRows.SignInAsync(browser, _email, _password)).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var options = await PostWithOriginAsync(browser, "/api/auth/mfa/passkeys/options");
        using var setup = await browser.PostAsync("/api/auth/mfa/authenticator/setup", null, TestContext.Current.CancellationToken);
        using var codes = await browser.PostAsync("/api/auth/mfa/recovery-codes", null, TestContext.Current.CancellationToken);
        using var signOut = await browser.PostAsync("/api/auth/sign-out", null, TestContext.Current.CancellationToken);

        options.StatusCode.ShouldBe(HttpStatusCode.OK);
        setup.StatusCode.ShouldBe(HttpStatusCode.OK);
        codes.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        signOut.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await browser.GetAsync("/api/auth/mfa", TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("DELETE", "/api/auth/sessions/00000000-0000-0000-0000-000000000000")]
    [InlineData("POST", "/api/auth/sessions/sign-out-others")]
    [InlineData("GET", "/api/backoffice/settings/security")]
    [InlineData("PUT", "/api/backoffice/settings/security")]
    public async Task A_limited_session_is_refused_everywhere_else(string method, string path)
    {
        using var browser = SignInRows.Browser(_api, _hostA);
        (await SignInRows.SignInAsync(browser, _email, _password)).StatusCode.ShouldBe(HttpStatusCode.OK);
        using var request = new HttpRequestMessage(new HttpMethod(method), path)
        {
            Content = method == "PUT" ? JsonContent.Create(new { requireStaffMfa = false }) : null,
        };

        using var response = await browser.SendAsync(request, TestContext.Current.CancellationToken);

        await ShouldBeMfaSetupRequiredAsync(response);
    }

    [Fact]
    public async Task A_limited_session_cant_remove_methods_or_read_codes_the_account_gained_elsewhere()
    {
        using var limited = SignInRows.Browser(_api, _hostA);
        (await SignInRows.SignInAsync(limited, _email, _password)).StatusCode.ShouldBe(HttpStatusCode.OK);
        using var elsewhere = SignInRows.Browser(_api, _hostB);
        (await SignInRows.SignInAsync(elsewhere, _email, _password)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var key = await AuthenticatorKeyAsync(elsewhere);
        await SignInRows.WithTheSameStampAsync(sql, _userId, async () =>
            (await elsewhere.PostAsJsonAsync(
                "/api/auth/mfa/authenticator/confirm", new { code = SignInRows.CodeFor(key, _time.GetUtcNow()) }, TestContext.Current.CancellationToken))
                .StatusCode.ShouldBe(HttpStatusCode.OK));

        using var codes = await limited.PostAsync("/api/auth/mfa/recovery-codes", null, TestContext.Current.CancellationToken);
        using var turnOff = await limited.DeleteAsync("/api/auth/mfa/authenticator", TestContext.Current.CancellationToken);
        using var sessions = await SignInRows.ListSessionsAsync(limited);

        await ShouldBeMfaSetupRequiredAsync(codes);
        await ShouldBeMfaSetupRequiredAsync(turnOff);
        await ShouldBeMfaSetupRequiredAsync(sessions);
    }

    [Fact]
    public async Task A_limited_session_cant_turn_itself_full_by_adding_a_method_once_the_account_has_mfa_elsewhere()
    {
        using var limited = SignInRows.Browser(_api, _hostA);
        (await SignInRows.SignInAsync(limited, _email, _password)).StatusCode.ShouldBe(HttpStatusCode.OK);
        using var elsewhere = SignInRows.Browser(_api, _hostB);
        (await SignInRows.SignInAsync(elsewhere, _email, _password)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var first = await AuthenticatorKeyAsync(elsewhere);
        await SignInRows.WithTheSameStampAsync(sql, _userId, async () =>
            (await elsewhere.PostAsJsonAsync(
                "/api/auth/mfa/authenticator/confirm", new { code = SignInRows.CodeFor(first, _time.GetUtcNow()) }, TestContext.Current.CancellationToken))
                .StatusCode.ShouldBe(HttpStatusCode.OK));

        using var setup = await limited.PostAsync("/api/auth/mfa/authenticator/setup", null, TestContext.Current.CancellationToken);
        using var passkey = await limited.PostAsJsonAsync("/api/auth/mfa/passkeys", new { credential = new { } }, TestContext.Current.CancellationToken);
        using var sessions = await SignInRows.ListSessionsAsync(limited);

        setup.StatusCode.ShouldBe(HttpStatusCode.Conflict, "an authenticator is already on");
        await ShouldBeMfaSetupRequiredAsync(passkey);
        await ShouldBeMfaSetupRequiredAsync(sessions);
    }

    [Fact]
    public async Task A_limited_session_part_way_through_setup_cant_finish_once_the_account_gained_mfa_elsewhere()
    {
        using var limited = SignInRows.Browser(_api, _hostA);
        (await SignInRows.SignInAsync(limited, _email, _password)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var key = await AuthenticatorKeyAsync(limited);
        await using (var connection = await sql.OpenAsync(DbLogin.Migrator))
        await using (var command = new Microsoft.Data.SqlClient.SqlCommand("UPDATE [identity].[User] SET TwoFactorEnabled = 1 WHERE Id = @id", connection))
        {
            command.Parameters.AddWithValue("@id", _userId);
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        using var confirm = await limited.PostAsJsonAsync(
            "/api/auth/mfa/authenticator/confirm", new { code = SignInRows.CodeFor(key, _time.GetUtcNow()) }, TestContext.Current.CancellationToken);
        using var setupAgain = await limited.PostAsync("/api/auth/mfa/authenticator/setup", null, TestContext.Current.CancellationToken);
        using var options = await PostWithOriginAsync(limited, "/api/auth/mfa/passkeys/options");
        using var status = await limited.GetAsync("/api/auth/mfa", TestContext.Current.CancellationToken);

        await ShouldBeMfaSetupRequiredAsync(confirm);
        await ShouldBeMfaSetupRequiredAsync(setupAgain);
        await ShouldBeMfaSetupRequiredAsync(options);
        status.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Turning_the_setting_off_frees_a_limited_session_only_at_its_next_sign_in()
    {
        using var browser = SignInRows.Browser(_api, _hostA);
        (await SignInRows.SignInAsync(browser, _email, _password)).StatusCode.ShouldBe(HttpStatusCode.OK);
        await SignInRows.RequireStaffMfaAsync(sql, _tenantA, required: false);

        using var stillLimited = await SignInRows.ListSessionsAsync(browser);
        using var again = await SignInRows.SignInAsync(browser, _email, _password);
        using var full = await SignInRows.ListSessionsAsync(browser);

        await ShouldBeMfaSetupRequiredAsync(stillLimited);
        (await ReadAsync(again)).GetProperty("mfaSetupRequired").GetBoolean().ShouldBeFalse();
        full.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_limited_session_stays_limited_through_the_5_minute_stamp_check()
    {
        using var browser = SignInRows.Browser(_api, _hostA);
        (await SignInRows.SignInAsync(browser, _email, _password)).StatusCode.ShouldBe(HttpStatusCode.OK);
        _time.Advance(TimeSpan.FromMinutes(6));

        using var mfa = await browser.GetAsync("/api/auth/mfa", TestContext.Current.CancellationToken);
        using var sessions = await SignInRows.ListSessionsAsync(browser);

        mfa.StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldBeMfaSetupRequiredAsync(sessions);
    }

    [Fact]
    public async Task Requiring_mfa_in_one_restaurant_does_not_limit_sign_in_to_another()
    {
        using var browser = SignInRows.Browser(_api, _hostB);

        using var signIn = await SignInRows.SignInAsync(browser, _email, _password);

        (await ReadAsync(signIn)).GetProperty("mfaSetupRequired").GetBoolean().ShouldBeFalse();
    }

    private static async Task<string> AuthenticatorKeyAsync(HttpClient browser)
    {
        using var setup = await browser.PostAsync("/api/auth/mfa/authenticator/setup", null, TestContext.Current.CancellationToken);
        setup.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await ReadAsync(setup)).GetProperty("sharedKey").GetString()!;
    }

    private async Task<HttpResponseMessage> PostWithOriginAsync(HttpClient browser, string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("Origin", $"https://{_hostA}");
        return await browser.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);

    private static async Task ShouldBeMfaSetupRequiredAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var problem = await response.ReadProblemAsync();
        problem.GetProperty("code").GetString().ShouldBe("auth.mfa_setup_required");
        problem.GetProperty("title").GetString().ShouldBe("Set up MFA first");
    }
}
