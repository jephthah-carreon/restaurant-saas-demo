using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Api.Auth;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.Auth;

/// <summary>
/// Password reset (D7.4 (3)): the same answer whether or not the email has an account here, a link valid for 30
/// minutes and once, every session ended, and no sign-in, so MFA still applies.
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class PasswordResetTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    private readonly string _host = $"reset-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _otherHost = $"reset-other-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private WebApplicationFactory<Program> _api = null!;
    private Guid _tenant;
    private Guid _userId;
    private string _email = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _api = sql.Api.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(_time)));
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "reset");
        var other = await TenantRows.AddPlacedTenantAsync(sql, "reset-other");
        await TenantRows.AddHostAsync(sql, _tenant, _host);
        await TenantRows.AddHostAsync(sql, other, _otherHost);
        _email = $"staff-{Guid.NewGuid():N}@bean.test";
        _userId = await SignInRows.AddAccountAsync(sql, _email, _password);
        await SignInRows.AddMemberAsync(sql, _tenant, _userId);
        await SignInRows.AddMemberAsync(sql, other, _userId);
    }

    public async ValueTask DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task A_reset_sets_the_new_password_once_and_ends_every_session_without_signing_in()
    {
        using var laptop = SignInRows.Browser(_api, _host);
        await SignInRows.SignedInAsync(laptop, _email, _password);
        using var browser = SignInRows.Browser(_api, _host);

        using var requested = await RequestAsync(browser, _email);

        requested.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var mail = await InviteRows.QueuedEmailAsync(sql, _email);
        mail.Body.ShouldContain($"https://{_host}/manage/reset-password#token=");
        mail.Demo.ShouldBeFalse();
        var token = InviteRows.TokenIn(mail.Body);
        var newPassword = SignInRows.NewPassword();

        using var confirmed = await ConfirmAsync(browser, token, newPassword);

        confirmed.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        confirmed.Headers.TryGetValues("Set-Cookie", out var cookies).ShouldBeFalse(string.Join("; ", cookies ?? []));
        (await SignInRows.ListSessionsAsync(laptop)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await SignInRows.SignInAsync(browser, _email, _password)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        await SignInRows.SignedInAsync(browser, _email, newPassword);
        await InviteTests.ShouldBeProblemAsync(
            await ConfirmAsync(SignInRows.Browser(_api, _host), token, SignInRows.NewPassword()),
            HttpStatusCode.BadRequest,
            "password.reset_invalid");
    }

    [Fact]
    public async Task An_unknown_email_gets_the_same_answer_and_no_mail()
    {
        using var browser = SignInRows.Browser(_api, _host);
        var outsider = $"outsider-{Guid.NewGuid():N}@bean.test";
        await SignInRows.AddAccountAsync(sql, outsider, _password);

        using var unknown = await RequestAsync(browser, $"nobody-{Guid.NewGuid():N}@bean.test");
        using var notMember = await RequestAsync(browser, outsider);

        unknown.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        notMember.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        (await unknown.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))
            .ShouldBe(await notMember.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        (await InviteRows.QueuedEmailCountAsync(sql)).ShouldBe(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_request_waits_its_turn_whether_or_not_the_email_has_an_account(bool known)
    {
        using var browser = SignInRows.Browser(_api, _host);
        var email = known ? _email : $"nobody-{Guid.NewGuid():N}@bean.test";
        Task<HttpResponseMessage> request;
        using (await _api.Services.GetRequiredService<SignInAttemptLock>()
            .AcquireAsync(SignInAttemptLock.ForEmail(email.ToUpperInvariant()), TestContext.Current.CancellationToken))
        {
            request = RequestAsync(browser, email);
            var wait = Task.Delay(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);
            (await Task.WhenAny(request, wait)).ShouldBe(wait);
        }

        using var answered = await request;
        answered.StatusCode.ShouldBe(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task A_link_expires_after_thirty_minutes_and_works_only_on_the_host_it_came_from()
    {
        using var browser = SignInRows.Browser(_api, _host);
        await RequestAsync(browser, _email);
        var token = InviteRows.TokenIn((await InviteRows.QueuedEmailAsync(sql, _email)).Body);

        await InviteTests.ShouldBeProblemAsync(
            await ConfirmAsync(SignInRows.Browser(_api, _otherHost), token, SignInRows.NewPassword()),
            HttpStatusCode.BadRequest,
            "password.reset_invalid");

        _time.Advance(TimeSpan.FromMinutes(29));
        // Only a link that still works gets as far as the password rules.
        await InviteTests.ShouldBeProblemAsync(await ConfirmAsync(browser, token, "weak"), HttpStatusCode.BadRequest, "request.invalid");

        _time.Advance(TimeSpan.FromMinutes(1));
        await InviteTests.ShouldBeProblemAsync(
            await ConfirmAsync(browser, token, SignInRows.NewPassword()), HttpStatusCode.BadRequest, "password.reset_invalid");
        await SignInRows.SignedInAsync(browser, _email, _password);
    }

    [Fact]
    public async Task A_weak_password_is_refused_and_the_link_still_works()
    {
        using var browser = SignInRows.Browser(_api, _host);
        await RequestAsync(browser, _email);
        var token = InviteRows.TokenIn((await InviteRows.QueuedEmailAsync(sql, _email)).Body);

        using var weak = await ConfirmAsync(browser, token, "short");

        weak.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await weak.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken))
            .GetProperty("errors").TryGetProperty("NewPassword", out _).ShouldBeTrue();
        (await ConfirmAsync(browser, token, SignInRows.NewPassword())).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task After_a_reset_an_account_with_MFA_still_needs_its_second_factor()
    {
        await SignInRows.AddAuthenticatorAsync(sql, _userId);
        using var browser = SignInRows.Browser(_api, _host);
        await RequestAsync(browser, _email);
        var token = InviteRows.TokenIn((await InviteRows.QueuedEmailAsync(sql, _email)).Body);
        var newPassword = SignInRows.NewPassword();
        (await ConfirmAsync(browser, token, newPassword)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using var signIn = await SignInRows.SignInAsync(browser, _email, newPassword);

        signIn.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        (await SignInRows.ListSessionsAsync(browser)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_demo_persona_cant_be_reset()
    {
        await SignInRows.MakeDemoPersonaAsync(sql, _userId);

        using var requested = await RequestAsync(SignInRows.Browser(_api, _host), _email);

        requested.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        (await InviteRows.QueuedEmailCountAsync(sql)).ShouldBe(0);
    }

    [Fact]
    public async Task A_second_request_within_five_minutes_sends_no_second_link()
    {
        using var browser = SignInRows.Browser(_api, _host);
        await RequestAsync(browser, _email);
        _time.Advance(TimeSpan.FromMinutes(4));

        (await RequestAsync(browser, _email)).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        (await InviteRows.QueuedEmailCountAsync(sql)).ShouldBe(1);

        _time.Advance(TimeSpan.FromMinutes(2));
        await RequestAsync(browser, _email);
        (await InviteRows.QueuedEmailCountAsync(sql)).ShouldBe(2);
    }

    [Fact]
    public async Task A_reset_ends_the_other_open_link_and_clears_lockout()
    {
        using var browser = SignInRows.Browser(_api, _host);
        await RequestAsync(browser, _email);
        _time.Advance(TimeSpan.FromMinutes(6));
        await RequestAsync(browser, _email);
        var tokens = await InviteRows.QueuedTokensAsync(sql, _email);
        await SignInRows.LockOutAsync(sql, _userId);
        var newPassword = SignInRows.NewPassword();

        (await ConfirmAsync(browser, tokens[1], newPassword)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await InviteTests.ShouldBeProblemAsync(
            await ConfirmAsync(browser, tokens[0], SignInRows.NewPassword()), HttpStatusCode.BadRequest, "password.reset_invalid");
        (await SignInRows.LockoutAsync(sql, _userId)).ShouldBe((null, 0));
        await SignInRows.SignedInAsync(browser, _email, newPassword);
    }

    [Fact]
    public async Task A_reset_doesnt_end_a_lock_by_staff()
    {
        using var browser = SignInRows.Browser(_api, _host);
        await RequestAsync(browser, _email);
        var token = InviteRows.TokenIn((await InviteRows.QueuedEmailAsync(sql, _email)).Body);
        await SignInRows.SetLockoutEndAsync(sql, _userId, User.StaffLockEnd);
        _time.Advance(TimeSpan.FromMinutes(6));

        (await RequestAsync(browser, _email)).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        await InviteTests.ShouldBeProblemAsync(
            await ConfirmAsync(browser, token, SignInRows.NewPassword()), HttpStatusCode.BadRequest, "password.reset_invalid");

        (await InviteRows.QueuedTokensAsync(sql, _email)).ShouldHaveSingleItem();
        (await SignInRows.LockoutAsync(sql, _userId)).LockoutEnd.ShouldBe(User.StaffLockEnd);
    }

    [Fact]
    public async Task Two_confirms_with_one_link_set_only_one_password()
    {
        using var browser = SignInRows.Browser(_api, _host);
        await RequestAsync(browser, _email);
        var token = InviteRows.TokenIn((await InviteRows.QueuedEmailAsync(sql, _email)).Body);
        using var other = SignInRows.Browser(_api, _host);
        await other.GetAsync("/api/auth/csrf-token", TestContext.Current.CancellationToken);
        var passwords = new[] { SignInRows.NewPassword(), SignInRows.NewPassword() };

        var answers = await Task.WhenAll(ConfirmAsync(browser, token, passwords[0]), ConfirmAsync(other, token, passwords[1]));

        answers.Count(answer => answer.StatusCode == HttpStatusCode.NoContent).ShouldBe(1);
        var winner = passwords[Array.FindIndex(answers, answer => answer.StatusCode == HttpStatusCode.NoContent)];
        await SignInRows.SignedInAsync(SignInRows.Browser(_api, _host), _email, winner);
    }

    [Fact]
    public async Task A_session_on_another_restaurant_ends_at_its_next_stamp_check()
    {
        using var elsewhere = SignInRows.Browser(_api, _otherHost);
        await SignInRows.SignedInAsync(elsewhere, _email, _password);
        using var browser = SignInRows.Browser(_api, _host);
        await RequestAsync(browser, _email);
        var token = InviteRows.TokenIn((await InviteRows.QueuedEmailAsync(sql, _email)).Body);
        (await ConfirmAsync(browser, token, SignInRows.NewPassword())).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        _time.Advance(TimeSpan.FromMinutes(6));

        (await SignInRows.ListSessionsAsync(elsewhere)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("sign out the others")]
    [InlineData("set MFA up")]
    public async Task A_session_that_a_reset_ended_cant_renew_itself(string how)
    {
        using var elsewhere = SignInRows.Browser(_api, _otherHost);
        await SignInRows.SignedInAsync(elsewhere, _email, _password);
        using var browser = SignInRows.Browser(_api, _host);
        await RequestAsync(browser, _email);
        var token = InviteRows.TokenIn((await InviteRows.QueuedEmailAsync(sql, _email)).Body);
        (await ConfirmAsync(browser, token, SignInRows.NewPassword())).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using var renewed = await elsewhere.PostAsync(
            how == "set MFA up" ? "/api/auth/mfa/authenticator/setup" : "/api/auth/sessions/sign-out-others", null, TestContext.Current.CancellationToken);

        renewed.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        _time.Advance(TimeSpan.FromMinutes(6));
        (await SignInRows.ListSessionsAsync(elsewhere)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_reset_keeps_the_lockout_of_an_account_with_MFA()
    {
        await SignInRows.AddAuthenticatorAsync(sql, _userId);
        using var browser = SignInRows.Browser(_api, _host);
        await RequestAsync(browser, _email);
        var token = InviteRows.TokenIn((await InviteRows.QueuedEmailAsync(sql, _email)).Body);
        await SignInRows.LockOutAsync(sql, _userId);

        (await ConfirmAsync(browser, token, SignInRows.NewPassword())).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await SignInRows.LockoutAsync(sql, _userId)).LockoutEnd.ShouldNotBeNull();
    }

    [Fact]
    public async Task A_request_and_a_reset_wait_for_the_accounts_turn()
    {
        using var browser = SignInRows.Browser(_api, _host);
        using var other = SignInRows.Browser(_api, _host);
        await other.GetAsync("/api/auth/csrf-token", TestContext.Current.CancellationToken);
        await RequestAsync(browser, _email);
        var token = InviteRows.TokenIn((await InviteRows.QueuedEmailAsync(sql, _email)).Body);

        Task<HttpResponseMessage> request, reset;
        using (await _api.Services.GetRequiredService<SignInAttemptLock>().AcquireAsync(SignInAttemptLock.ForUser(_userId), TestContext.Current.CancellationToken))
        {
            request = RequestAsync(other, _email);
            reset = ConfirmAsync(browser, token, SignInRows.NewPassword());
            var wait = Task.Delay(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);
            (await Task.WhenAny(request, reset, wait)).ShouldBe(wait);
        }

        (await reset).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await request).StatusCode.ShouldBe(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task A_reset_is_in_the_restaurants_audit_log()
    {
        using var browser = SignInRows.Browser(_api, _host);
        await RequestAsync(browser, _email);
        var token = InviteRows.TokenIn((await InviteRows.QueuedEmailAsync(sql, _email)).Body);

        (await ConfirmAsync(browser, token, SignInRows.NewPassword())).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await SignInRows.AuditedAsync(sql, _tenant, "account.")).ShouldBe(["account.password_reset"]);
    }

    [Theory]
    [InlineData("Aa1!567", HttpStatusCode.BadRequest)]
    [InlineData("Aa1!5678", HttpStatusCode.NoContent)]
    public async Task A_password_needs_8_characters(string password, HttpStatusCode answer)
    {
        using var browser = SignInRows.Browser(_api, _host);
        await RequestAsync(browser, _email);
        var token = InviteRows.TokenIn((await InviteRows.QueuedEmailAsync(sql, _email)).Body);

        (await ConfirmAsync(browser, token, password)).StatusCode.ShouldBe(answer);
    }

    private static Task<HttpResponseMessage> RequestAsync(HttpClient browser, string email) =>
        browser.PostAsJsonAsync("/api/auth/password-reset", new { email }, TestContext.Current.CancellationToken);

    private static Task<HttpResponseMessage> ConfirmAsync(HttpClient browser, string token, string newPassword) =>
        browser.PostAsJsonAsync("/api/auth/password-reset/confirm", new { token, newPassword }, TestContext.Current.CancellationToken);
}
