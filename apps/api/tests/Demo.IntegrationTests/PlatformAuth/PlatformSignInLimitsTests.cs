using System.Net;
using System.Net.Http.Json;
using Demo.Api.Auth;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Errors;
using Demo.Platform.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.PlatformAuth;

/// <summary>What bounds guessing at a platform account, and how long a half-finished or demo sign-in lasts (D7.3, D7.5).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class PlatformSignInLimitsTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    private readonly string _password = SignInRows.NewPassword();
    private readonly string _email = SignInRows.NewEmail("staff");
    private WebApplicationFactory<Program> _api = null!;
    private Guid _userId;
    private string _key = "";
    private IReadOnlyList<string> _codes = [];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _api = sql.Api.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Demo:Enabled", "true");
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(_time));
        });
        _userId = await PlatformRows.AddStaffAsync(sql, _email, _password);
        (_key, _codes) = await PlatformRows.AddMfaAsync(sql, _userId);
    }

    public async ValueTask DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task Five_wrong_second_factor_codes_lock_the_account_and_then_the_right_one_is_refused()
    {
        using var browser = await PendingAsync();
        for (var i = 0; i < 5; i++)
        {
            (await PlatformRows.LockoutAsync(sql, _userId)).LockoutEnd.ShouldBeNull();
            await SecondFactorAsync(browser, new { code = WrongCode() }, HttpStatusCode.Unauthorized);
        }

        (await PlatformRows.LockoutAsync(sql, _userId)).LockoutEnd.ShouldNotBeNull();
        await SecondFactorAsync(browser, new { code = RightCode() }, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_step_up_that_waited_for_its_turn_isnt_counted_once_the_account_is_locked()
    {
        using var browser = PlatformRows.Browser(_api);
        await PlatformRows.SignedInAsync(browser, _email, _password, RightCode());
        _time.Advance(TimeSpan.FromMinutes(6));

        Task<HttpResponseMessage> stepUp;
        using (await _api.Services.GetRequiredService<SignInAttemptLock>().AcquireAsync(SignInAttemptLock.ForUser(_userId), Token))
        {
            stepUp = browser.PostAsJsonAsync("/api/platform/auth/step-up", new { code = WrongCode() }, Token);
            var wait = Task.Delay(TimeSpan.FromSeconds(3), Token);
            (await Task.WhenAny(stepUp, wait)).ShouldBe(wait);
            await PlatformRows.LockAsync(sql, _userId, _time.GetUtcNow().AddHours(1));
        }

        using var refused = await stepUp;
        await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.BadRequest, ErrorCatalogue.MfaCodeInvalid.Code);
        (await PlatformRows.LockoutAsync(sql, _userId)).AccessFailedCount.ShouldBe(0);
    }

    [Fact]
    public async Task The_right_password_between_wrong_codes_keeps_the_count()
    {
        for (var i = 0; i < 5; i++)
        {
            using var browser = await PendingAsync();
            await SecondFactorAsync(browser, new { code = WrongCode() }, HttpStatusCode.Unauthorized);
        }

        (await PlatformRows.LockoutAsync(sql, _userId)).LockoutEnd.ShouldNotBeNull();
    }

    [Fact]
    public async Task A_sign_in_waiting_for_its_second_factor_ends_after_5_minutes()
    {
        using var inTime = await PendingAsync();
        using var late = await PendingAsync();

        _time.Advance(TimeSpan.FromMinutes(4));
        await SecondFactorAsync(inTime, new { recoveryCode = _codes[0] }, HttpStatusCode.OK);
        _time.Advance(TimeSpan.FromMinutes(2));
        await SecondFactorAsync(late, new { recoveryCode = _codes[1] }, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_sign_in_waiting_for_its_second_factor_ends_when_the_account_signs_out()
    {
        using var other = await PendingAsync();
        await SecondFactorAsync(other, new { recoveryCode = _codes[0] }, HttpStatusCode.OK);
        using var browser = await PendingAsync();

        using var signedOut = await other.PostAsync("/api/platform/auth/sign-out", null, Token);

        signedOut.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await SecondFactorAsync(browser, new { code = RightCode() }, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_sign_out_ends_every_session_even_when_the_account_changes_in_the_same_moment()
    {
        using var laptop = await PendingAsync();
        await SecondFactorAsync(laptop, new { recoveryCode = _codes[0] }, HttpStatusCode.OK);
        await using var racing = _api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton(sql).AddScoped<UserManager<PlatformUser>, ChangedMeanwhile>()));
        using var phone = PlatformRows.Browser(racing);
        await PlatformRows.SignInAsync(phone, _email, _password);
        await SecondFactorAsync(phone, new { recoveryCode = _codes[1] }, HttpStatusCode.OK);

        using var signedOut = await phone.PostAsync("/api/platform/auth/sign-out", null, Token);

        signedOut.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        _time.Advance(TimeSpan.FromMinutes(6));
        (await laptop.GetAsync("/api/platform/tenants", Token)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_demo_admin_who_stays_active_is_signed_out_after_2_hours()
    {
        using var browser = PlatformRows.Browser(_api);
        (await browser.PostAsync("/api/platform/auth/demo", null, Token)).StatusCode.ShouldBe(HttpStatusCode.OK);
        for (var i = 0; i < 7; i++)
        {
            _time.Advance(TimeSpan.FromMinutes(17));
            (await browser.GetAsync("/api/platform/tenants", Token)).StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        _time.Advance(TimeSpan.FromMinutes(2));
        (await browser.GetAsync("/api/platform/tenants", Token)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private string RightCode() => SignInRows.CodeFor(_key, _time.GetUtcNow());

    private string WrongCode() => SignInRows.WrongCodeFor(_key, _time.GetUtcNow());

    private async Task<HttpClient> PendingAsync()
    {
        var browser = PlatformRows.Browser(_api);
        using var response = await PlatformRows.SignInAsync(browser, _email, _password);
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        return browser;
    }

    private static async Task SecondFactorAsync(HttpClient browser, object body, HttpStatusCode expected)
    {
        using var response = await PlatformRows.SecondFactorAsync(browser, body);
        response.StatusCode.ShouldBe(expected);
    }

    /// <summary>Changes the account in another scope just before its first new security stamp is saved.</summary>
    private sealed class ChangedMeanwhile(
        SqlServerFixture sql, IUserStore<PlatformUser> store, IOptions<IdentityOptions> options, IPasswordHasher<PlatformUser> hasher,
        IEnumerable<IUserValidator<PlatformUser>> userValidators, IEnumerable<IPasswordValidator<PlatformUser>> passwordValidators,
        ILookupNormalizer normalizer, IdentityErrorDescriber errors, IServiceProvider services, ILogger<UserManager<PlatformUser>> logger)
        : UserManager<PlatformUser>(store, options, hasher, userValidators, passwordValidators, normalizer, errors, services, logger)
    {
        private bool _changed;

        public override async Task<IdentityResult> UpdateSecurityStampAsync(PlatformUser user)
        {
            if (!_changed)
            {
                _changed = true;
                await PlatformRows.RenameAsync(sql, user.Id, "Renamed");
            }

            return await base.UpdateSecurityStampAsync(user);
        }
    }
}
