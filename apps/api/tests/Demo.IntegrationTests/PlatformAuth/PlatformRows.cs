using System.Net;
using System.Net.Http.Json;
using Demo.Data.Identity;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.PlatformAuth;

/// <summary>Platform staff accounts and admin-host browsers for the platform sign-in tests.</summary>
internal static class PlatformRows
{
    public const string AdminHost = "admin.demo.localhost";

    public static async Task<Guid> AddStaffAsync(SqlServerFixture sql, string email, string password)
    {
        Guid id = Guid.Empty;
        await WithUsersAsync(sql, async users =>
        {
            var user = new PlatformUser { UserName = email, Email = email, DisplayName = "Platform staff" };
            var created = await users.CreateAsync(user, password);
            id = user.Id;
            return created;
        });
        return id;
    }

    /// <summary>Turns on an authenticator app and 10 recovery codes for the account; returns the secret and the codes.</summary>
    public static async Task<(string Key, IReadOnlyList<string> Codes)> AddMfaAsync(SqlServerFixture sql, Guid userId)
    {
        string key = string.Empty;
        IReadOnlyList<string> codes = [];
        await ChangeAsync(sql, userId, async (users, user) =>
        {
            (await users.ResetAuthenticatorKeyAsync(user)).Succeeded.ShouldBeTrue();
            key = (await users.GetAuthenticatorKeyAsync(user))!;
            codes = (await users.GenerateNewTwoFactorRecoveryCodesAsync(user, 10))!.ToList();
            return await users.SetTwoFactorEnabledAsync(user, true);
        });
        return (key, codes);
    }

    public static async Task<(DateTimeOffset? LockoutEnd, int AccessFailedCount)> LockoutAsync(SqlServerFixture sql, Guid userId)
    {
        await using var connection = await sql.OpenAsync();
        await using var command = new SqlCommand(
            "SELECT LockoutEnd, AccessFailedCount FROM [platform].PlatformUser WHERE Id = @id", connection);
        command.Parameters.AddWithValue("@id", userId);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        (await reader.ReadAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        return (reader.IsDBNull(0) ? null : reader.GetDateTimeOffset(0), reader.GetInt32(1));
    }

    public static HttpClient Browser(WebApplicationFactory<Program> api) => SignInRows.Browser(api, AdminHost);

    public static HttpClient Browser(WebApplicationFactory<Program> api, CookieContainer cookies) =>
        SignInRows.Browser(api, AdminHost, cookies);

    public static async Task<HttpResponseMessage> SignInAsync(HttpClient browser, string email, string password) =>
        await browser.PostAsJsonAsync("/api/platform/auth/sign-in", new { email, password }, TestContext.Current.CancellationToken);

    public static async Task<HttpResponseMessage> SecondFactorAsync(HttpClient browser, object body) =>
        await browser.PostAsJsonAsync("/api/platform/auth/sign-in/second-factor", body, TestContext.Current.CancellationToken);

    /// <summary>Signs in with the password and an authenticator code, and checks the session is full.</summary>
    public static async Task SignedInAsync(HttpClient browser, string email, string password, string code)
    {
        using var first = await SignInAsync(browser, email, password);
        first.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        using var second = await SecondFactorAsync(browser, new { code });
        second.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    public static Task RenameAsync(SqlServerFixture sql, Guid userId, string displayName) =>
        ChangeAsync(sql, userId, (users, user) =>
        {
            user.DisplayName = displayName;
            return users.UpdateAsync(user);
        });

    public static Task LockAsync(SqlServerFixture sql, Guid userId, DateTimeOffset until) =>
        ChangeAsync(sql, userId, (users, user) => users.SetLockoutEndDateAsync(user, until));

    public static Task DeleteAsync(SqlServerFixture sql, Guid userId) =>
        ChangeAsync(sql, userId, (users, user) => users.DeleteAsync(user));

    private static Task ChangeAsync(SqlServerFixture sql, Guid userId, Func<UserManager<PlatformUser>, PlatformUser, Task<IdentityResult>> change) =>
        WithUsersAsync(sql, async users => await change(users, (await users.FindByIdAsync(userId.ToString()))!));

    private static async Task WithUsersAsync(SqlServerFixture sql, Func<UserManager<PlatformUser>, Task<IdentityResult>> change)
    {
        await using var services = sql.CreateServices(TimeProvider.System, services => services
            .AddLogging()
            .AddIdentityCore<PlatformUser>()
            .AddUserStore<PlatformUserStore>(), DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<PlatformUser>>();
        var result = await change(users);
        result.Succeeded.ShouldBeTrue(string.Join("; ", result.Errors.Select(error => error.Code)));
    }
}
