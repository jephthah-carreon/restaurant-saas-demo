using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Access;
using Demo.Platform.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.Auth;

/// <summary>Staff invites (D7.4 (2)): single use, 7 days, stored hashed, tied to the email, within the inviter's reach.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class InviteTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    private readonly string _host = $"invite-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _otherHost = $"other-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private WebApplicationFactory<Program> _api = null!;
    private Guid _tenant;
    private Guid _otherTenant;
    private string _owner = string.Empty;
    private Guid _cookRole;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _api = sql.Api.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(_time)));
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "invite");
        _otherTenant = await TenantRows.AddPlacedTenantAsync(sql, "invite-other");
        await TenantRows.AddHostAsync(sql, _tenant, _host);
        await TenantRows.AddHostAsync(sql, _otherTenant, _otherHost);
        _owner = SignInRows.NewEmail("owner");
        await SignInRows.AddOwnerAsync(sql, _tenant, await SignInRows.AddAccountAsync(sql, _owner, _password));
        _cookRole = await InviteRows.AddRoleAsync(sql, _tenant, Permissions.Orders.Read);
    }

    public async ValueTask DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task An_invited_person_joins_with_a_new_account_once_and_can_then_sign_in()
    {
        var email = NewAddress("cook");
        using var owner = await SignedInAsync(_owner);

        using var invited = await InviteAsync(owner, email, _cookRole);

        invited.StatusCode.ShouldBe(HttpStatusCode.Created);
        var mail = await InviteRows.QueuedEmailAsync(sql, email);
        mail.Demo.ShouldBeFalse();
        mail.Body.ShouldContain($"https://{_host}/accept-invite#token=");
        var token = InviteRows.TokenIn(mail.Body);
        (await InviteRows.StoredTokenHashesAsync(sql)).ShouldContain(hash => hash.SequenceEqual(AccountTokens.Hash(token)));

        using var browser = SignInRows.Browser(_api, _host);
        var lookup = await (await PostAsync(browser, "/api/auth/invites/lookup", new { token }))
            .Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        lookup.GetProperty("email").GetString().ShouldBe(email);
        lookup.GetProperty("accountExists").GetBoolean().ShouldBeFalse();

        var newPassword = SignInRows.NewPassword();
        using var accepted = await PostAsync(browser, "/api/auth/invites/accept", new { token, password = newPassword });
        accepted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await SignInRows.SignedInAsync(browser, email, newPassword);

        using var again = await PostAsync(SignInRows.Browser(_api, _host), "/api/auth/invites/accept", new { token, password = newPassword });
        await ShouldBeProblemAsync(again, HttpStatusCode.BadRequest, "invite.invalid");
    }

    [Fact]
    public async Task An_existing_account_joins_with_its_own_password_and_a_wrong_one_is_refused()
    {
        var email = NewAddress("chef");
        var userId = await SignInRows.AddAccountAsync(sql, email, _password);
        await SignInRows.AddMemberAsync(sql, _otherTenant, userId);
        using var owner = await SignedInAsync(_owner);
        (await InviteAsync(owner, email, _cookRole)).StatusCode.ShouldBe(HttpStatusCode.Created);
        var token = InviteRows.TokenIn((await InviteRows.QueuedEmailAsync(sql, email)).Body);
        using var browser = SignInRows.Browser(_api, _host);

        using var wrong = await PostAsync(browser, "/api/auth/invites/accept", new { token, password = SignInRows.NewPassword() });
        await ShouldBeProblemAsync(wrong, HttpStatusCode.Unauthorized, "auth.sign_in_failed");

        using var right = await PostAsync(browser, "/api/auth/invites/accept", new { token, password = _password });
        right.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await SignInRows.SignedInAsync(browser, email, _password);
    }

    [Fact]
    public async Task A_browser_signed_in_as_another_account_cant_accept()
    {
        var email = NewAddress("server");
        using var owner = await SignedInAsync(_owner);
        (await InviteAsync(owner, email, _cookRole)).StatusCode.ShouldBe(HttpStatusCode.Created);
        var token = InviteRows.TokenIn((await InviteRows.QueuedEmailAsync(sql, email)).Body);

        using var accepted = await PostAsync(owner, "/api/auth/invites/accept", new { token, password = _password });

        await ShouldBeProblemAsync(accepted, HttpStatusCode.Forbidden, "invite.wrong_account");
    }

    [Fact]
    public async Task An_invite_expires_after_seven_days_and_works_only_on_its_own_restaurant()
    {
        var email = NewAddress("host");
        using var owner = await SignedInAsync(_owner);
        (await InviteAsync(owner, email, _cookRole)).StatusCode.ShouldBe(HttpStatusCode.Created);
        var token = InviteRows.TokenIn((await InviteRows.QueuedEmailAsync(sql, email)).Body);

        using var elsewhere = await PostAsync(SignInRows.Browser(_api, _otherHost), "/api/auth/invites/lookup", new { token });
        await ShouldBeProblemAsync(elsewhere, HttpStatusCode.BadRequest, "invite.invalid");

        _time.Advance(TimeSpan.FromDays(7));
        using var expired = await PostAsync(
            SignInRows.Browser(_api, _host), "/api/auth/invites/accept", new { token, password = SignInRows.NewPassword() });
        await ShouldBeProblemAsync(expired, HttpStatusCode.BadRequest, "invite.invalid");
    }

    [Fact]
    public async Task A_second_invite_to_an_open_invite_or_a_member_is_refused()
    {
        var email = NewAddress("twice");
        using var owner = await SignedInAsync(_owner);
        (await InviteAsync(owner, email, _cookRole)).StatusCode.ShouldBe(HttpStatusCode.Created);

        await ShouldBeProblemAsync(await InviteAsync(owner, email, _cookRole), HttpStatusCode.Conflict, "invite.pending");
        await ShouldBeProblemAsync(await InviteAsync(owner, _owner, _cookRole), HttpStatusCode.Conflict, "invite.already_member");
    }

    [Fact]
    public async Task An_inviter_can_give_only_a_role_and_stores_within_their_own()
    {
        var manager = SignInRows.NewEmail("manager");
        var managerId = await SignInRows.AddAccountAsync(sql, manager, _password);
        await SignInRows.AddMemberWithRoleAsync(sql, _tenant, managerId, null, Permissions.Staff.Write, Permissions.Staff.Read);
        var ownerRole = await InviteRows.RoleIdAsync(sql, _tenant, SystemRoleKeys.Owner);
        using var browser = await SignedInAsync(manager);

        using var refused = await InviteAsync(browser, NewAddress("too-much"), ownerRole);

        var problem = await ShouldBeProblemAsync(refused, HttpStatusCode.Forbidden, "permission.grant_refused");
        problem.GetProperty("missing").EnumerateArray().Select(key => key.GetString()).ShouldContain(Permissions.Settings.Write);
        (await InviteRows.QueuedEmailCountAsync(sql)).ShouldBe(0);
    }

    [Fact]
    public async Task A_member_without_staff_write_cant_invite()
    {
        var cook = SignInRows.NewEmail("cook");
        await SignInRows.AddMemberWithRoleAsync(
            sql, _tenant, await SignInRows.AddAccountAsync(sql, cook, _password), null, Permissions.Staff.Read);
        using var browser = await SignedInAsync(cook);

        using var refused = await InviteAsync(browser, NewAddress("nope"), _cookRole);

        await ShouldBeProblemAsync(refused, HttpStatusCode.Forbidden, "permission.denied");
    }

    [Fact]
    public async Task A_shared_demo_restaurants_invite_mail_stays_in_the_app()
    {
        await TenantRows.MarkSeededAsync(sql, _tenant);
        var email = NewAddress("demo");
        using var owner = await SignedInAsync(_owner);

        (await InviteAsync(owner, email, _cookRole)).StatusCode.ShouldBe(HttpStatusCode.Created);

        (await InviteRows.QueuedEmailAsync(sql, email)).Demo.ShouldBeTrue();
    }

    private static string NewAddress(string name) => $"{name}-{Guid.NewGuid():N}@bean.test";

    private async Task<HttpClient> SignedInAsync(string email)
    {
        var browser = SignInRows.Browser(_api, _host);
        await SignInRows.SignedInAsync(browser, email, _password);
        return browser;
    }

    private static Task<HttpResponseMessage> InviteAsync(HttpClient browser, string email, Guid roleId) =>
        PostAsync(browser, "/api/backoffice/staff/invites", new { email, displayName = "New starter", roleId, allStores = true });

    private static Task<HttpResponseMessage> PostAsync(HttpClient browser, string path, object body) =>
        browser.PostAsJsonAsync(path, body, TestContext.Current.CancellationToken);

    internal static async Task<JsonElement> ShouldBeProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.ShouldBe(status, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        problem.GetProperty("code").GetString().ShouldBe(code);
        return problem;
    }
}

/// <summary>Rows the invite and password-reset tests read or add, as the jobs login.</summary>
internal static class InviteRows
{
    public static async Task<Guid> AddRoleAsync(SqlServerFixture sql, Guid tenantId, params string[] permissionKeys)
    {
        var membershipUser = await SignInRows.AddAccountAsync(sql, SignInRows.NewEmail("role-holder"), null);
        await SignInRows.AddMemberWithRoleAsync(sql, tenantId, membershipUser, null, permissionKeys);
        await using var connection = await sql.OpenAsync(DbLogin.Jobs);
        await using var command = new SqlCommand(
            "SELECT RoleId FROM app.Membership WHERE TenantId = @tenant AND UserId = @user", connection);
        command.Parameters.AddWithValue("@tenant", tenantId);
        command.Parameters.AddWithValue("@user", membershipUser);
        return (Guid)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    public static async Task<Guid> RoleIdAsync(SqlServerFixture sql, Guid tenantId, string systemKey)
    {
        await using var connection = await sql.OpenAsync(DbLogin.Jobs);
        await using var command = new SqlCommand(
            "SELECT Id FROM app.Role WHERE TenantId = @tenant AND SystemKey = @key", connection);
        command.Parameters.AddWithValue("@tenant", tenantId);
        command.Parameters.AddWithValue("@key", systemKey);
        return (Guid)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    public static async Task<(string Body, bool Demo)> QueuedEmailAsync(SqlServerFixture sql, string to)
    {
        await using var connection = await sql.OpenAsync(DbLogin.Jobs);
        await using var command = new SqlCommand("SELECT TextBody, Demo FROM ops.OutgoingEmail WHERE [To] = @to", connection);
        command.Parameters.AddWithValue("@to", to);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        (await reader.ReadAsync(TestContext.Current.CancellationToken)).ShouldBeTrue($"No email queued to {to}.");
        var row = (reader.GetString(0), reader.GetBoolean(1));
        (await reader.ReadAsync(TestContext.Current.CancellationToken)).ShouldBeFalse($"More than one email queued to {to}.");
        return row;
    }

    public static async Task<int> QueuedEmailCountAsync(SqlServerFixture sql)
    {
        await using var connection = await sql.OpenAsync(DbLogin.Jobs);
        await using var command = new SqlCommand("SELECT COUNT(*) FROM ops.OutgoingEmail", connection);
        return (int)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    public static async Task<List<byte[]>> StoredTokenHashesAsync(SqlServerFixture sql)
    {
        await using var connection = await sql.OpenAsync(DbLogin.Jobs);
        await using var command = new SqlCommand(
            "SELECT TokenHash FROM app.Invite UNION ALL SELECT TokenHash FROM ops.PasswordReset", connection);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var hashes = new List<byte[]>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            hashes.Add((byte[])reader[0]);
        }

        return hashes;
    }

    /// <summary>The token in the link in an email body.</summary>
    public static string TokenIn(string body)
    {
        const string Marker = "#token=";
        var start = body.IndexOf(Marker, StringComparison.Ordinal) + Marker.Length;
        var end = body.IndexOfAny([' ', '\n', '\r'], start);
        return end < 0 ? body[start..] : body[start..end];
    }
}
