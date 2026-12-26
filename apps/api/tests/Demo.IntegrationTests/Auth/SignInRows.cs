using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Demo.Data;
using Demo.Data.Identity;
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
    public static async Task<Guid> AddAccountAsync(SqlServerFixture sql, string email, string? password)
    {
        await using var services = sql.CreateServices(TimeProvider.System, services => services
            .AddLogging()
            .AddIdentityCore<User>()
            .AddEntityFrameworkStores<DemoDbContext>()
            .AddUserStore<DemoUserStore>());
        await using var scope = services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var user = new User { UserName = email, Email = email };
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

    /// <summary>Gives the account a membership in the tenant with the Owner system role.</summary>
    public static Task<Guid> AddOwnerAsync(SqlServerFixture sql, Guid tenantId, Guid userId) =>
        InTenantAsync(sql, tenantId, async db =>
        {
            var role = new Role { Name = "Owner", IsSystem = true, SystemKey = SystemRoleKeys.Owner };
            db.Roles.Add(role);
            var membership = new Membership { RoleId = role.Id, DisplayName = "Owner", UserId = userId, AllStores = true };
            db.Memberships.Add(membership);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            return membership.Id;
        });

    /// <summary>Gives the account a membership with a system role (by key) or a custom role holding the keys.</summary>
    public static Task<Guid> AddMemberWithRoleAsync(
        SqlServerFixture sql, Guid tenantId, Guid userId, string? systemKey, params string[] permissionKeys) =>
        InTenantAsync(sql, tenantId, async db =>
        {
            var role = systemKey is null
                ? new Role { Name = $"Role {Guid.NewGuid():N}" }
                : new Role { Name = systemKey, IsSystem = true, SystemKey = systemKey };
            db.Roles.Add(role);
            db.RolePermissions.AddRange(permissionKeys.Select(key => new RolePermission { RoleId = role.Id, PermissionKey = key }));
            var membership = new Membership { RoleId = role.Id, DisplayName = "Member", UserId = userId, AllStores = true };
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

    /// <summary>Turns on an authenticator app for the account and returns its secret.</summary>
    public static async Task<string> AddAuthenticatorAsync(SqlServerFixture sql, Guid userId)
    {
        string key = string.Empty;
        await ChangeAccountAsync(sql, userId, async (users, user) =>
        {
            (await users.ResetAuthenticatorKeyAsync(user)).Succeeded.ShouldBeTrue();
            key = (await users.GetAuthenticatorKeyAsync(user))!;
            return await users.SetTwoFactorEnabledAsync(user, true);
        });
        return key;
    }

    /// <summary>Gives the account 10 new recovery codes and returns them.</summary>
    public static async Task<IReadOnlyList<string>> AddRecoveryCodesAsync(SqlServerFixture sql, Guid userId)
    {
        IReadOnlyList<string> codes = [];
        await ChangeAccountAsync(sql, userId, async (users, user) =>
        {
            codes = (await users.GenerateNewTwoFactorRecoveryCodesAsync(user, 10))!.ToList();
            return IdentityResult.Success;
        });
        return codes;
    }

    /// <summary>The authenticator code for the secret at a time.</summary>
    public static string CodeFor(string key, DateTimeOffset at) =>
        Totp.Compute(Totp.DecodeKey(key), Totp.StepAt(at)).ToString("D6", CultureInfo.InvariantCulture);

    /// <summary>A 6-digit code the key gives for none of the steps from 2 before to 2 after <paramref name="at"/>.</summary>
    public static string WrongCodeFor(string key, DateTimeOffset at)
    {
        var near = Enumerable.Range(-2, 5).Select(offset => CodeFor(key, at + TimeSpan.FromSeconds(30 * offset))).ToHashSet();
        return Enumerable.Range(0, 6).Select(digit => new string((char)('0' + digit), 6)).First(code => !near.Contains(code));
    }

    public static Task SetLockoutEndAsync(SqlServerFixture sql, Guid userId, DateTimeOffset? end) =>
        ChangeAccountAsync(sql, userId, (users, user) => users.SetLockoutEndDateAsync(user, end));

    /// <summary>The account's lockout end and failure count, as stored.</summary>
    public static async Task<(DateTimeOffset? LockoutEnd, int AccessFailedCount)> LockoutAsync(SqlServerFixture sql, Guid userId)
    {
        await using var connection = await sql.OpenAsync();
        await using var command = new SqlCommand(
            "SELECT LockoutEnd, AccessFailedCount FROM [identity].[User] WHERE Id = @id", connection);
        command.Parameters.AddWithValue("@id", userId);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        (await reader.ReadAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        return (reader.IsDBNull(0) ? null : reader.GetDateTimeOffset(0), reader.GetInt32(1));
    }

    public static async Task<HttpResponseMessage> SecondFactorAsync(HttpClient browser, object body) =>
        await browser.PostAsJsonAsync("/api/auth/sign-in/second-factor", body, TestContext.Current.CancellationToken);

    /// <summary>The cookie a response sets, as a <c>Cookie</c> header value.</summary>
    public static string Cookie(HttpResponseMessage response, string name) =>
        response.Headers.GetValues("Set-Cookie").Single(cookie => cookie.StartsWith(name + "=", StringComparison.Ordinal)).Split(";")[0];

    public static Task MakeDemoPersonaAsync(SqlServerFixture sql, Guid userId) =>
        ChangeAccountAsync(sql, userId, (users, user) =>
        {
            user.IsDemoPersona = true;
            return users.UpdateAsync(user);
        });

    /// <summary>Sets the tenant's "Require MFA for all staff" setting, adding its settings row when it has none.</summary>
    public static Task RequireStaffMfaAsync(SqlServerFixture sql, Guid tenantId, bool required) =>
        InTenantAsync(sql, tenantId, async db =>
        {
            var settings = await db.TenantSettings.SingleOrDefaultAsync(TestContext.Current.CancellationToken);
            if (settings is null)
            {
                settings = new TenantSettings();
                db.TenantSettings.Add(settings);
            }

            settings.RequireStaffMfa = required;
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

    /// <summary>Whether the account has MFA on, as stored.</summary>
    public static async Task<bool> TwoFactorEnabledAsync(SqlServerFixture sql, Guid userId)
    {
        await using var connection = await sql.OpenAsync();
        await using var command = new SqlCommand("SELECT TwoFactorEnabled FROM [identity].[User] WHERE Id = @id", connection);
        command.Parameters.AddWithValue("@id", userId);
        return (bool)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    public static Task UpdateSecurityStampAsync(SqlServerFixture sql, Guid userId) =>
        ChangeAccountAsync(sql, userId, (users, user) => users.UpdateSecurityStampAsync(user));

    /// <summary>Runs a change to the account's MFA and puts its security stamp back, so that older sessions still count.</summary>
    public static async Task WithTheSameStampAsync(SqlServerFixture sql, Guid userId, Func<Task> change)
    {
        await using var connection = await sql.OpenAsync(DbLogin.Migrator);
        await using var read = new SqlCommand("SELECT SecurityStamp FROM [identity].[User] WHERE Id = @id", connection);
        read.Parameters.AddWithValue("@id", userId);
        var stamp = (string)(await read.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
        await change();
        await using var restore = new SqlCommand("UPDATE [identity].[User] SET SecurityStamp = @stamp WHERE Id = @id", connection);
        restore.Parameters.AddWithValue("@stamp", stamp);
        restore.Parameters.AddWithValue("@id", userId);
        await restore.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Locks the account as failed sign-ins do, on the wall clock.</summary>
    public static Task LockOutAsync(SqlServerFixture sql, Guid userId) =>
        SetLockoutEndAsync(sql, userId, DateTimeOffset.UtcNow.AddMinutes(15));

    private static async Task ChangeAccountAsync(
        SqlServerFixture sql, Guid userId, Func<UserManager<User>, User, Task<IdentityResult>> change)
    {
        await using var services = sql.CreateServices(TimeProvider.System, services => services
            .AddLogging()
            .AddIdentityCore<User>()
            .AddEntityFrameworkStores<DemoDbContext>()
            .AddUserStore<DemoUserStore>());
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

    /// <summary>What the restaurant's audit log says was done, oldest first, for the actions that start with <paramref name="prefix"/>.</summary>
    public static async Task<List<string>> AuditedAsync(SqlServerFixture sql, Guid tenantId, string prefix)
    {
        await using var connection = await sql.OpenAsync(DbLogin.Migrator);
        await using var command = new SqlCommand(
            "SELECT Action FROM [audit].AuditLog WHERE TenantId = @tenant AND Action LIKE @prefix + '%' ORDER BY Seq", connection);
        command.Parameters.AddWithValue("@tenant", tenantId);
        command.Parameters.AddWithValue("@prefix", prefix);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var actions = new List<string>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            actions.Add(reader.GetString(0));
        }

        return actions;
    }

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
