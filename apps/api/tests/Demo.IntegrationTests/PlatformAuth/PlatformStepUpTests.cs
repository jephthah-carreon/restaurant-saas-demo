using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Errors;
using Demo.Platform.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.PlatformAuth;

/// <summary>
/// Risky platform actions need MFA in the last 5 minutes (D7.3 (3)); step-up renews it with a code. Platform passkeys
/// belong to the admin host (D7.3 (4)).
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class PlatformStepUpTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string StepUpProbe = "/api/platform/test/step-up";

    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    private readonly string _password = SignInRows.NewPassword();
    private WebApplicationFactory<Program> _api = null!;
    private string _email = string.Empty;
    private Guid _userId;
    private string _key = string.Empty;
    private IReadOnlyList<string> _codes = [];

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _api = sql.Api.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(_time)));
        _email = SignInRows.NewEmail("staff");
        _userId = await PlatformRows.AddStaffAsync(sql, _email, _password);
        (_key, _codes) = await PlatformRows.AddMfaAsync(sql, _userId);
    }

    public async ValueTask DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task A_risky_action_needs_MFA_in_the_last_5_minutes()
    {
        using var browser = await SignedInAsync();

        using var fresh = await browser.GetAsync(StepUpProbe, TestContext.Current.CancellationToken);
        _time.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1));
        using var stale = await browser.GetAsync(StepUpProbe, TestContext.Current.CancellationToken);
        using var session = await browser.GetAsync("/api/platform/auth/session", TestContext.Current.CancellationToken);

        fresh.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await ProblemResponse.ShouldBeAsync(stale, HttpStatusCode.Forbidden, ErrorCatalogue.StepUpRequired.Code);
        session.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task An_admin_host_endpoint_that_declares_nothing_is_refused_to_signed_in_staff()
    {
        using var browser = await SignedInAsync();

        using var response = await browser.GetAsync("/api/platform/test/undeclared", TestContext.Current.CancellationToken);

        await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.Forbidden, ErrorCatalogue.PermissionDenied.Code);
    }

    [Fact]
    public async Task Stepping_up_with_a_code_or_a_recovery_code_renews_the_window()
    {
        using var browser = await SignedInAsync();
        _time.Advance(TimeSpan.FromMinutes(10));

        using var withCode = await StepUpAsync(browser, new { code = SignInRows.CodeFor(_key, _time.GetUtcNow()) });
        using var afterCode = await browser.GetAsync(StepUpProbe, TestContext.Current.CancellationToken);
        _time.Advance(TimeSpan.FromMinutes(10));
        using var withRecovery = await StepUpAsync(browser, new { recoveryCode = _codes[1] });
        using var afterRecovery = await browser.GetAsync(StepUpProbe, TestContext.Current.CancellationToken);
        using var sessionResponse = await browser.GetAsync("/api/platform/auth/session", TestContext.Current.CancellationToken);
        var session = await sessionResponse.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);

        withCode.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        afterCode.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        withRecovery.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        afterRecovery.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        session.GetProperty("stepUpUntil").GetDateTimeOffset().ShouldBe(_time.GetUtcNow() + TimeSpan.FromMinutes(5), TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task A_wrong_code_is_refused_and_five_lock_the_account()
    {
        using var browser = await SignedInAsync();
        _time.Advance(TimeSpan.FromMinutes(10));

        using var wrong = await StepUpAsync(browser, new { code = SignInRows.WrongCodeFor(_key, _time.GetUtcNow()) });
        for (var attempt = 1; attempt < 5; attempt++)
        {
            using var again = await StepUpAsync(browser, new { code = SignInRows.WrongCodeFor(_key, _time.GetUtcNow()) });
        }

        using var right = await StepUpAsync(browser, new { code = SignInRows.CodeFor(_key, _time.GetUtcNow()) });
        using var probe = await browser.GetAsync(StepUpProbe, TestContext.Current.CancellationToken);

        await ProblemResponse.ShouldBeAsync(wrong, HttpStatusCode.BadRequest, ErrorCatalogue.MfaCodeInvalid.Code);
        await ProblemResponse.ShouldBeAsync(right, HttpStatusCode.BadRequest, ErrorCatalogue.MfaCodeInvalid.Code);
        await ProblemResponse.ShouldBeAsync(probe, HttpStatusCode.Forbidden, ErrorCatalogue.StepUpRequired.Code);
        (await PlatformRows.LockoutAsync(sql, _userId)).LockoutEnd.ShouldNotBeNull();
    }

    [Fact]
    public async Task Wrong_codes_while_locked_do_not_extend_the_lockout()
    {
        using var browser = await SignedInAsync();
        _time.Advance(TimeSpan.FromMinutes(10));
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var wrong = await StepUpAsync(browser, new { code = SignInRows.WrongCodeFor(_key, _time.GetUtcNow()) });
        }

        var locked = await PlatformRows.LockoutAsync(sql, _userId);
        _time.Advance(TimeSpan.FromMinutes(1));
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var whileLocked = await StepUpAsync(browser, new { code = SignInRows.WrongCodeFor(_key, _time.GetUtcNow()) });
            await ProblemResponse.ShouldBeAsync(whileLocked, HttpStatusCode.BadRequest, ErrorCatalogue.MfaCodeInvalid.Code);
        }

        (await PlatformRows.LockoutAsync(sql, _userId)).ShouldBe(locked);
    }

    [Fact]
    public async Task A_code_used_for_step_up_cannot_be_used_again()
    {
        using var browser = await SignedInAsync();
        _time.Advance(TimeSpan.FromMinutes(10));
        var code = SignInRows.CodeFor(_key, _time.GetUtcNow());

        using var first = await StepUpAsync(browser, new { code });
        using var replay = await StepUpAsync(browser, new { code });

        first.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await ProblemResponse.ShouldBeAsync(replay, HttpStatusCode.BadRequest, ErrorCatalogue.MfaCodeInvalid.Code);
    }

    [Fact]
    public async Task Step_up_needs_a_platform_session()
    {
        using var browser = PlatformRows.Browser(_api);

        using var response = await StepUpAsync(browser, new { code = SignInRows.CodeFor(_key, _time.GetUtcNow()) });

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Platform_passkeys_belong_to_the_admin_host_and_tenant_passkeys_to_the_bare_domain()
    {
        await using var scope = _api.Services.CreateAsyncScope();
        var accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        accessor.HttpContext = new DefaultHttpContext { RequestServices = scope.ServiceProvider };

        var platform = JsonDocument.Parse(await scope.ServiceProvider.GetRequiredService<SignInManager<PlatformUser>>().MakePasskeyRequestOptionsAsync(null));
        var tenant = JsonDocument.Parse(await scope.ServiceProvider.GetRequiredService<SignInManager<User>>().MakePasskeyRequestOptionsAsync(null));

        platform.RootElement.GetProperty("rpId").GetString().ShouldBe("admin.demo.localhost");
        tenant.RootElement.GetProperty("rpId").GetString().ShouldBe("demo.localhost");
    }

    private async Task<HttpClient> SignedInAsync()
    {
        var browser = PlatformRows.Browser(_api);
        await PlatformRows.SignedInAsync(browser, _email, _password, SignInRows.CodeFor(_key, _time.GetUtcNow()));
        return browser;
    }

    private static async Task<HttpResponseMessage> StepUpAsync(HttpClient browser, object body) =>
        await browser.PostAsJsonAsync("/api/platform/auth/step-up", body, TestContext.Current.CancellationToken);
}
