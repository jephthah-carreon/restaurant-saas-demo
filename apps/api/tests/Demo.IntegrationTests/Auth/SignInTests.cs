using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Api.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Auth;

/// <summary>
/// Sign-in on a tenant host, through the API's pipeline as the tenant API login: it needs the password and a membership
/// in the host's tenant, and every failure looks the same.
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class SignInTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly string _hostA = $"a-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _hostB = $"b-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private Guid _tenantA;
    private Guid _tenantB;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenantA = await TenantRows.AddPlacedTenantAsync(sql, "sign-in-a");
        _tenantB = await TenantRows.AddPlacedTenantAsync(sql, "sign-in-b");
        await TenantRows.AddHostAsync(sql, _tenantA, _hostA);
        await TenantRows.AddHostAsync(sql, _tenantB, _hostB);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task A_member_signs_in_and_gets_a_session_row_for_this_tenant()
    {
        var email = SignInRows.NewEmail("member");
        var membershipId = await SignInRows.AddMemberAsync(sql, _tenantA, await SignInRows.AddAccountAsync(sql, email, _password));
        using var browser = SignInRows.Browser(sql.Api, _hostA);

        var sessionId = await SignInRows.SignedInAsync(browser, email, _password);

        var row = (await SignInRows.SessionRowsAsync(sql)).ShouldHaveSingleItem();
        row.Id.ShouldBe(sessionId);
        row.TenantId.ShouldBe(_tenantA);
        row.MembershipId.ShouldBe(membershipId);
        row.Device.ShouldBe("Chrome on Windows");
        row.RevokedAtUtc.ShouldBeNull();
        row.LastSeenAtUtc.ShouldBe(row.CreatedAtUtc);
        row.ExpiresAtUtc.ShouldBe(row.CreatedAtUtc + TimeSpan.FromDays(7));
        (await SignInRows.ListSessionsAsync(browser)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_cookie_is_http_only_secure_lax_and_for_this_host_only()
    {
        var email = SignInRows.NewEmail("cookie");
        await SignInRows.AddMemberAsync(sql, _tenantA, await SignInRows.AddAccountAsync(sql, email, _password));
        using var client = sql.Api.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri($"https://{_hostA}"),
            HandleCookies = false,
        });

        using var response = await SignInRows.SignInAsync(client, email, _password);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var cookie = response.Headers.GetValues("Set-Cookie").ShouldHaveSingleItem().ToLowerInvariant();
        cookie.ShouldContain("; httponly");
        cookie.ShouldContain("; secure");
        cookie.ShouldContain("; samesite=lax");
        cookie.ShouldContain("; path=/");
        cookie.ShouldContain("; expires=");
        cookie.ShouldNotContain("domain=");
    }

    [Theory]
    [InlineData("unknown email")]
    [InlineData("wrong password")]
    [InlineData("no membership")]
    [InlineData("member of another tenant")]
    [InlineData("archived membership")]
    [InlineData("no password")]
    [InlineData("locked out")]
    [InlineData("two-factor on")]
    public async Task Every_failure_gets_the_same_401_and_no_session(string failure)
    {
        var (email, password) = await FailingSignInAsync(failure);
        using var client = sql.Api.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri($"https://{_hostA}"),
            HandleCookies = false,
        });

        using var response = await SignInRows.SignInAsync(client, email, password);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Headers.Contains("Set-Cookie").ShouldBeFalse();
        var problem = await response.ReadProblemAsync();
        Summary(problem).ShouldBe(new Dictionary<string, string>
        {
            ["status"] = "401",
            ["code"] = AuthEndpoints.SignInFailedCode,
            ["title"] = "Sign-in failed",
            ["detail"] = "The email or password is incorrect, or you don't have access to this restaurant.",
        });
        (await SignInRows.SessionRowsAsync(sql)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("unknown email")]
    [InlineData("wrong password")]
    [InlineData("no membership")]
    [InlineData("member of another tenant")]
    [InlineData("archived membership")]
    [InlineData("no password")]
    [InlineData("locked out")]
    [InlineData("two-factor on")]
    public async Task Every_failure_checks_one_password_like_a_wrong_password_does(string failure)
    {
        var hasher = new CountingPasswordHasher();
        await using var api = sql.Api.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddScoped<IPasswordHasher<User>>(_ => hasher)));
        var (email, password) = await FailingSignInAsync(failure);
        using var browser = SignInRows.Browser(api, _hostA);

        using var response = await SignInRows.SignInAsync(browser, email, password);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        hasher.Verifications.ShouldBe(1);
    }

    [Fact]
    public async Task A_request_without_an_email_is_a_validation_problem()
    {
        using var browser = SignInRows.Browser(sql.Api, _hostA);

        using var response = await browser.PostAsJsonAsync(
            "/api/auth/sign-in", new { email = "", password = _password }, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).GetProperty("errors").TryGetProperty("Email", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task Signing_in_again_in_the_same_browser_ends_the_previous_session()
    {
        var email = SignInRows.NewEmail("again");
        await SignInRows.AddMemberAsync(sql, _tenantA, await SignInRows.AddAccountAsync(sql, email, _password));
        using var browser = SignInRows.Browser(sql.Api, _hostA);
        var first = await SignInRows.SignedInAsync(browser, email, _password);

        var second = await SignInRows.SignedInAsync(browser, email, _password);

        var rows = await SignInRows.SessionRowsAsync(sql);
        rows.Single(row => row.Id == first).RevokedAtUtc.ShouldNotBeNull();
        rows.Single(row => row.Id == second).RevokedAtUtc.ShouldBeNull();
    }

    [Fact]
    public async Task Signing_in_as_someone_else_in_the_same_browser_ends_the_first_accounts_session()
    {
        var first = SignInRows.NewEmail("first");
        var second = SignInRows.NewEmail("second");
        await SignInRows.AddMemberAsync(sql, _tenantA, await SignInRows.AddAccountAsync(sql, first, _password));
        await SignInRows.AddMemberAsync(sql, _tenantA, await SignInRows.AddAccountAsync(sql, second, _password));
        using var browser = SignInRows.Browser(sql.Api, _hostA);
        var firstSession = await SignInRows.SignedInAsync(browser, first, _password);

        var secondSession = await SignInRows.SignedInAsync(browser, second, _password);

        var rows = await SignInRows.SessionRowsAsync(sql);
        rows.Single(row => row.Id == firstSession).RevokedAtUtc.ShouldNotBeNull();
        rows.Single(row => row.Id == secondSession).RevokedAtUtc.ShouldBeNull();
    }

    [Fact]
    public async Task A_member_of_two_tenants_signs_in_to_each_host_separately()
    {
        var email = SignInRows.NewEmail("both");
        var userId = await SignInRows.AddAccountAsync(sql, email, _password);
        await SignInRows.AddMemberAsync(sql, _tenantA, userId);
        await SignInRows.AddMemberAsync(sql, _tenantB, userId);
        using var browser = SignInRows.Browser(sql.Api, _hostA);
        await SignInRows.SignedInAsync(browser, email, _password);

        using var onB = await browser.GetAsync($"https://{_hostB}/api/auth/sessions", TestContext.Current.CancellationToken);

        onB.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private async Task<(string Email, string Password)> FailingSignInAsync(string failure)
    {
        var email = SignInRows.NewEmail(failure.Replace(' ', '-'));
        switch (failure)
        {
            case "unknown email":
                break;
            case "wrong password":
                await SignInRows.AddMemberAsync(sql, _tenantA, await SignInRows.AddAccountAsync(sql, email, _password));
                return (email, SignInRows.NewPassword());
            case "no membership":
                await SignInRows.AddAccountAsync(sql, email, _password);
                break;
            case "member of another tenant":
                await SignInRows.AddMemberAsync(sql, _tenantB, await SignInRows.AddAccountAsync(sql, email, _password));
                break;
            case "archived membership":
                var membershipId = await SignInRows.AddMemberAsync(sql, _tenantA, await SignInRows.AddAccountAsync(sql, email, _password));
                await SignInRows.ArchiveMemberAsync(sql, _tenantA, membershipId);
                break;
            case "no password":
                await SignInRows.AddMemberAsync(sql, _tenantA, await SignInRows.AddAccountAsync(sql, email, password: null));
                break;
            case "locked out":
                var lockedOut = await SignInRows.AddAccountAsync(sql, email, _password);
                await SignInRows.AddMemberAsync(sql, _tenantA, lockedOut);
                await SignInRows.LockOutAsync(sql, lockedOut);
                break;
            case "two-factor on":
                await SignInRows.AddMemberAsync(sql, _tenantA, await SignInRows.AddAccountAsync(sql, email, _password, twoFactor: true));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(failure), failure, null);
        }

        return (email, _password);
    }

    private static Dictionary<string, string> Summary(JsonElement problem) => new()
    {
        ["status"] = problem.GetProperty("status").GetInt32().ToString(System.Globalization.CultureInfo.InvariantCulture),
        ["code"] = problem.GetProperty("code").GetString()!,
        ["title"] = problem.GetProperty("title").GetString()!,
        ["detail"] = problem.GetProperty("detail").GetString()!,
    };

    private sealed class CountingPasswordHasher : IPasswordHasher<User>
    {
        private readonly PasswordHasher<User> _inner = new();
        private int _verifications;

        public int Verifications => _verifications;

        public string HashPassword(User user, string password) => _inner.HashPassword(user, password);

        public PasswordVerificationResult VerifyHashedPassword(User user, string hashedPassword, string providedPassword)
        {
            Interlocked.Increment(ref _verifications);
            return _inner.VerifyHashedPassword(user, hashedPassword, providedPassword);
        }
    }
}
