using System.Net;
using Demo.Api.Auth;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.Auth;

/// <summary>
/// Five failed attempts in a row, wrong passwords and wrong codes together, lock the account for 15 minutes; a locked
/// account gets the same answer as any failed sign-in.
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class LockoutTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    private readonly string _host = $"lock-{Guid.NewGuid():N}.demo.localhost";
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
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "lockout");
        await TenantRows.AddHostAsync(sql, _tenant, _host);
        _email = SignInRows.NewEmail("lockout");
        _userId = await SignInRows.AddAccountAsync(sql, _email, _password);
        await SignInRows.AddMemberAsync(sql, _tenant, _userId);
    }

    public async ValueTask DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account_for_15_minutes()
    {
        var before = DateTimeOffset.UtcNow;
        await WrongPasswordsAsync(5);

        var (lockoutEnd, _) = await SignInRows.LockoutAsync(sql, _userId);
        lockoutEnd.ShouldNotBeNull();
        lockoutEnd.Value.ShouldBeInRange(before + TimeSpan.FromMinutes(15), DateTimeOffset.UtcNow + TimeSpan.FromMinutes(15));
        using var browser = SignInRows.Browser(_api, _host);
        using var right = await SignInRows.SignInAsync(browser, _email, _password);
        right.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await SignInRows.SessionRowsAsync(sql)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_failure_that_reaches_the_limit_doesnt_shorten_a_lock_by_staff()
    {
        await WrongPasswordsAsync(4);
        await SignInRows.SetLockoutEndAsync(sql, _userId, User.StaffLockEnd);

        await using var scope = _api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<FailedAttempts>().CountAsync(_userId, TestContext.Current.CancellationToken);

        (await SignInRows.LockoutAsync(sql, _userId)).ShouldBe((User.StaffLockEnd, 0));
    }

    [Fact]
    public async Task A_sign_in_for_an_unknown_email_waits_for_its_turn_like_a_known_one()
    {
        using var browser = SignInRows.Browser(_api, _host);
        var unknown = SignInRows.NewEmail("nobody");
        var attemptLock = _api.Services.GetRequiredService<SignInAttemptLock>();
        var key = SignInAttemptLock.ForEmail(_api.Services.GetRequiredService<ILookupNormalizer>().NormalizeEmail(unknown));

        using (await SignInRows.SignInAsync(browser, SignInRows.NewEmail("warm-up"), "Wrong-password-1!"))
        {
        }

        Task<HttpResponseMessage> pending;
        using (await attemptLock.AcquireAsync(key, TestContext.Current.CancellationToken))
        {
            pending = SignInRows.SignInAsync(browser, unknown, "Wrong-password-1!");
            using var other = SignInRows.Browser(_api, _host);
            using var otherEmail = await SignInRows.SignInAsync(other, SignInRows.NewEmail("other"), "Wrong-password-1!")
                .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            otherEmail.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            var first = await Task.WhenAny(pending, Task.Delay(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken));
            first.ShouldNotBe(pending);
        }

        using var response = await pending;
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_password_attempt_reads_a_lockout_set_while_it_waited_even_with_an_older_session()
    {
        using var browser = SignInRows.Browser(_api, _host);
        await SignInRows.SignedInAsync(browser, _email, _password);
        using (await browser.GetAsync("/api/auth/csrf-token", TestContext.Current.CancellationToken))
        {
        }

        _time.Advance(TimeSpan.FromMinutes(6));
        var attemptLock = _api.Services.GetRequiredService<SignInAttemptLock>();
        var key = SignInAttemptLock.ForEmail(_api.Services.GetRequiredService<ILookupNormalizer>().NormalizeEmail(_email));

        Task<HttpResponseMessage> pending;
        using (await attemptLock.AcquireAsync(key, TestContext.Current.CancellationToken))
        {
            pending = SignInRows.SignInAsync(browser, _email, _password);
            await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
            await SignInRows.LockOutAsync(sql, _userId);
        }

        using var response = await pending;
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_password_attempt_waits_for_a_second_step_of_the_same_account()
    {
        using var browser = SignInRows.Browser(_api, _host);
        using (await SignInRows.SignInAsync(browser, SignInRows.NewEmail("warm-up"), "Wrong-password-1!"))
        {
        }

        var attemptLock = _api.Services.GetRequiredService<SignInAttemptLock>();
        Task<HttpResponseMessage> pending;
        using (await attemptLock.AcquireAsync(SignInAttemptLock.ForUser(_userId), TestContext.Current.CancellationToken))
        {
            pending = SignInRows.SignInAsync(browser, _email, "Wrong-password-1!");
            using var other = SignInRows.Browser(_api, _host);
            using var otherEmail = await SignInRows.SignInAsync(other, SignInRows.NewEmail("other"), "Wrong-password-1!")
                .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            otherEmail.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            var first = await Task.WhenAny(pending, Task.Delay(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken));
            first.ShouldNotBe(pending);
        }

        using var response = await pending;
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Wrong_passwords_sent_at_once_get_five_checks_before_the_lockout()
    {
        var browsers = Enumerable.Range(0, 7).Select(_ => SignInRows.Browser(_api, _host)).ToList();

        var responses = await Task.WhenAll(browsers.Select(browser => SignInRows.SignInAsync(browser, _email, "Wrong-password-1!")));

        responses.ShouldAllBe(response => response.StatusCode == HttpStatusCode.Unauthorized);
        var (lockoutEnd, failures) = await SignInRows.LockoutAsync(sql, _userId);
        lockoutEnd.ShouldNotBeNull();
        failures.ShouldBe(0);
        foreach (var response in responses)
        {
            response.Dispose();
        }

        foreach (var browser in browsers)
        {
            browser.Dispose();
        }
    }

    [Fact]
    public async Task Four_wrong_passwords_do_not_lock_and_a_right_one_starts_the_count_again()
    {
        await WrongPasswordsAsync(4);
        using var browser = SignInRows.Browser(_api, _host);

        await SignInRows.SignedInAsync(browser, _email, _password);
        await WrongPasswordsAsync(1);

        (await SignInRows.LockoutAsync(sql, _userId)).ShouldBe((null, 1));
    }

    [Fact]
    public async Task The_account_signs_in_again_once_the_lockout_has_ended()
    {
        await WrongPasswordsAsync(5);
        await SignInRows.SetLockoutEndAsync(sql, _userId, DateTimeOffset.UtcNow - TimeSpan.FromSeconds(1));
        using var browser = SignInRows.Browser(_api, _host);

        await SignInRows.SignedInAsync(browser, _email, _password);

        (await SignInRows.LockoutAsync(sql, _userId)).AccessFailedCount.ShouldBe(0);
    }

    [Fact]
    public async Task Wrong_codes_and_wrong_passwords_count_together()
    {
        var key = await SignInRows.AddAuthenticatorAsync(sql, _userId);
        await WrongPasswordsAsync(2);
        using var browser = SignInRows.Browser(_api, _host);
        for (var attempt = 0; attempt < 3; attempt++)
        {
            using var step = await SignInRows.SignInAsync(browser, _email, _password);
            step.StatusCode.ShouldBe(HttpStatusCode.Accepted);
            using var wrong = await SignInRows.SecondFactorAsync(browser, new { code = WrongCode(key) });
            wrong.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        (await SignInRows.LockoutAsync(sql, _userId)).LockoutEnd.ShouldNotBeNull();
        using var afterLock = await SignInRows.SignInAsync(browser, _email, _password);
        afterLock.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task With_mfa_on_a_right_password_does_not_start_the_count_again()
    {
        var key = await SignInRows.AddAuthenticatorAsync(sql, _userId);
        using var browser = SignInRows.Browser(_api, _host);
        for (var attempt = 0; attempt < 4; attempt++)
        {
            using var step = await SignInRows.SignInAsync(browser, _email, _password);
            using var wrong = await SignInRows.SecondFactorAsync(browser, new { code = WrongCode(key) });
        }

        using var again = await SignInRows.SignInAsync(browser, _email, _password);
        again.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        using var fifth = await SignInRows.SecondFactorAsync(browser, new { code = WrongCode(key) });

        (await SignInRows.LockoutAsync(sql, _userId)).LockoutEnd.ShouldNotBeNull();
        using var right = await SignInRows.SecondFactorAsync(browser, new { code = SignInRows.CodeFor(key, _time.GetUtcNow()) });
        right.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_completed_second_factor_starts_the_count_again()
    {
        var key = await SignInRows.AddAuthenticatorAsync(sql, _userId);
        await WrongPasswordsAsync(3);
        using var browser = SignInRows.Browser(_api, _host);
        using var step = await SignInRows.SignInAsync(browser, _email, _password);

        using var right = await SignInRows.SecondFactorAsync(browser, new { code = SignInRows.CodeFor(key, _time.GetUtcNow()) });

        right.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await SignInRows.LockoutAsync(sql, _userId)).ShouldBe((null, 0));
    }

    private async Task WrongPasswordsAsync(int count)
    {
        using var browser = SignInRows.Browser(_api, _host);
        for (var attempt = 0; attempt < count; attempt++)
        {
            using var response = await SignInRows.SignInAsync(browser, _email, SignInRows.NewPassword());
            response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }
    }

    private string WrongCode(string key) => SignInRows.WrongCodeFor(key, _time.GetUtcNow());
}
