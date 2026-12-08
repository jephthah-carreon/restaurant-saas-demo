using System.Net;
using System.Net.Http.Json;
using Demo.Data;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Access;
using Demo.Platform.Identity;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Auth;

/// <summary>Accounts, memberships and browsers for the sign-in tests.</summary>
internal static class SignInRows
{
    public const string ChromeOnWindows =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    /// <summary>A password that meets Identity's default rules, new for each test run and never printed.</summary>
    public static string NewPassword() => $"Aa1!{Guid.NewGuid():N}";

    public static string NewEmail(string name) => $"{name}-{Guid.NewGuid():N}@example.test";

    /// <summary>Creates an account; without a password, like a demo persona's.</summary>
    public static async Task<Guid> AddAccountAsync(SqlServerFixture sql, string email, string? password, bool twoFactor = false)
    {
        await using var services = sql.CreateServices(TimeProvider.System, services => services
            .AddLogging()
            .AddIdentityCore<User>()
            .AddEntityFrameworkStores<DemoDbContext>());
        await using var scope = services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var user = new User { UserName = email, Email = email, TwoFactorEnabled = twoFactor };
        var created = password is null ? await users.CreateAsync(user) : await users.CreateAsync(user, password);
        created.Succeeded.ShouldBeTrue(string.Join("; ", created.Errors.Select(error => error.Code)));
        return user.Id;
    }

    /// <summary>Gives the account a membership in the tenant, with a role of its own.</summary>
    public static Task<Guid> AddMemberAsync(SqlServerFixture sql, Guid tenantId, Guid userId) =>
        InTenantAsync(sql, tenantId, async db =>
        {
            var role = new Role { Name = $"Role {Guid.NewGuid():N}" };
            db.Roles.Add(role);
            var membership = new Membership { RoleId = role.Id, DisplayName = "Member", UserId = userId };
            db.Memberships.Add(membership);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            return membership.Id;
        });

    public static Task ArchiveMemberAsync(SqlServerFixture sql, Guid tenantId, Guid membershipId) =>
        InTenantAsync(sql, tenantId, db => db.Memberships
            .Where(membership => membership.Id == membershipId)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(membership => membership.ArchivedAtUtc, DateTime.UtcNow),
                TestContext.Current.CancellationToken));

    public static Task UpdateSecurityStampAsync(SqlServerFixture sql, Guid userId) =>
        ChangeAccountAsync(sql, userId, (users, user) => users.UpdateSecurityStampAsync(user));

    public static Task LockOutAsync(SqlServerFixture sql, Guid userId) =>
        ChangeAccountAsync(sql, userId, (users, user) => users.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue));

    private static async Task ChangeAccountAsync(
        SqlServerFixture sql, Guid userId, Func<UserManager<User>, User, Task<IdentityResult>> change)
    {
        await using var services = sql.CreateServices(TimeProvider.System, services => services
            .AddLogging()
            .AddIdentityCore<User>()
            .AddEntityFrameworkStores<DemoDbContext>());
        await using var scope = services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        (await change(users, (await users.FindByIdAsync(userId.ToString()))!)).Succeeded.ShouldBeTrue();
    }

    /// <summary>The browser app on one host: its own cookie jar, no redirects, writes sent as the app sends them.</summary>
    public static HttpClient Browser(WebApplicationFactory<Program> api, string host) => Browser(api, host, new CookieContainer());

    public static HttpClient Browser(WebApplicationFactory<Program> api, string host, CookieContainer cookies) =>
        api.CreateDefaultClient(new Uri($"https://{host}"), new BrowserAppHandler(cookies), new CookieContainerHandler(cookies));

    /// <summary>The sign-in cookie a response sets, as a <c>Cookie</c> header value.</summary>
    public static string SessionCookie(HttpResponseMessage response) =>
        response.Headers.GetValues("Set-Cookie").Single(cookie => cookie.StartsWith("__Host-session=", StringComparison.Ordinal)).Split(";")[0];

    public static async Task<HttpResponseMessage> SignInAsync(HttpClient browser, string email, string password)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/sign-in")
        {
            Content = JsonContent.Create(new { email, password }),
        };
        request.Headers.UserAgent.ParseAdd(ChromeOnWindows);
        return await browser.SendAsync(request, TestContext.Current.CancellationToken);
    }

    public static async Task<Guid> SignedInAsync(HttpClient browser, string email, string password)
    {
        using var response = await SignInAsync(browser, email, password);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<SignInBody>(TestContext.Current.CancellationToken);
        return body!.SessionId;
    }

    public static Task<HttpResponseMessage> ListSessionsAsync(HttpClient browser) =>
        browser.GetAsync("/api/auth/sessions", TestContext.Current.CancellationToken);

    /// <summary>The session rows, read as the jobs login, which sees every tenant.</summary>
    public static async Task<List<SessionRow>> SessionRowsAsync(SqlServerFixture sql)
    {
        await using var connection = await sql.OpenAsync(DbLogin.Jobs);
        await using var command = new SqlCommand("""
            SELECT Id, TenantId, MembershipId, Device, CreatedAtUtc, LastSeenAtUtc, ExpiresAtUtc, RevokedAtUtc
            FROM ops.UserSession
            """, connection);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var rows = new List<SessionRow>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            rows.Add(new SessionRow(
                reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetString(3),
                reader.GetDateTime(4), reader.GetDateTime(5), reader.GetDateTime(6),
                reader.IsDBNull(7) ? null : reader.GetDateTime(7)));
        }

        return rows;
    }

    private static async Task<T> InTenantAsync<T>(SqlServerFixture sql, Guid tenantId, Func<DemoDbContext, Task<T>> work)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        return await work(scope.ServiceProvider.GetRequiredService<DemoDbContext>());
    }

    private static async Task InTenantAsync(SqlServerFixture sql, Guid tenantId, Func<DemoDbContext, Task> work) =>
        await InTenantAsync<int>(sql, tenantId, async db =>
        {
            await work(db);
            return 0;
        });
}

internal sealed record SignInBody(Guid SessionId, DateTimeOffset ExpiresAt);

internal sealed record SessionListBody(List<SessionBody> Sessions);

internal sealed record SessionBody(
    Guid Id, string Device, DateTimeOffset SignedInAt, DateTimeOffset LastActiveAt, DateTimeOffset ExpiresAt, bool IsCurrent);

internal sealed record SessionRow(
    Guid Id,
    Guid TenantId,
    Guid MembershipId,
    string Device,
    DateTime CreatedAtUtc,
    DateTime LastSeenAtUtc,
    DateTime ExpiresAtUtc,
    DateTime? RevokedAtUtc);
