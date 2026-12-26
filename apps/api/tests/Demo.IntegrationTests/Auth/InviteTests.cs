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
        mail.Body.ShouldContain($"https://{_host}/manage/accept-invite#token=");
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
    public async Task An_address_with_characters_beyond_letters_and_digits_can_be_invited_and_join()
    {
        var email = $"o'brien+{Guid.NewGuid():N}@bean.test";
        using var owner = await SignedInAsync(_owner);
        (await InviteAsync(owner, email, _cookRole)).StatusCode.ShouldBe(HttpStatusCode.Created);
        var token = InviteRows.TokenIn((await InviteRows.QueuedEmailAsync(sql, email)).Body);

        using var browser = SignInRows.Browser(_api, _host);
        var newPassword = SignInRows.NewPassword();
        using var accepted = await PostAsync(browser, "/api/auth/invites/accept", new { token, password = newPassword });

        accepted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await SignInRows.SignedInAsync(browser, email, newPassword);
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

        _time.Advance(TimeSpan.FromDays(7) - TimeSpan.FromMinutes(1));
        using var stillOpen = await PostAsync(SignInRows.Browser(_api, _host), "/api/auth/invites/lookup", new { token });
        stillOpen.StatusCode.ShouldBe(HttpStatusCode.OK);

        _time.Advance(TimeSpan.FromMinutes(1));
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
    public async Task An_owner_can_invite_another_owner()
    {
        using var owner = await SignedInAsync(_owner);

        using var invited = await InviteAsync(owner, NewAddress("partner"), await InviteRows.RoleIdAsync(sql, _tenant, SystemRoleKeys.Owner));

        invited.StatusCode.ShouldBe(HttpStatusCode.Created);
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
    public async Task A_shared_demo_restaurant_cant_invite()
    {
        await TenantRows.MarkSeededAsync(sql, _tenant);
        using var owner = await SignedInAsync(_owner);

        await ShouldBeProblemAsync(await InviteAsync(owner, NewAddress("demo"), _cookRole), HttpStatusCode.Forbidden, "demo.action_blocked");
        (await InviteRows.QueuedEmailCountAsync(sql)).ShouldBe(0);
    }

    [Fact]
    public async Task An_invite_whose_member_was_removed_cant_be_used()
    {
        var email = NewAddress("removed");
        using var owner = await SignedInAsync(_owner);
        using var invited = await InviteAsync(owner, email, _cookRole);
        var membershipId = (await invited.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken))
            .GetProperty("membershipId").GetGuid();
        var token = InviteRows.TokenIn((await InviteRows.QueuedEmailAsync(sql, email)).Body);
        await SignInRows.ArchiveMemberAsync(sql, _tenant, membershipId);
        using var browser = SignInRows.Browser(_api, _host);

        await ShouldBeProblemAsync(await PostAsync(browser, "/api/auth/invites/lookup", new { token }), HttpStatusCode.BadRequest, "invite.invalid");
        await ShouldBeProblemAsync(
            await PostAsync(browser, "/api/auth/invites/accept", new { token, password = SignInRows.NewPassword() }),
            HttpStatusCode.BadRequest,
            "invite.invalid");
    }

    [Fact]
    public async Task Two_accepts_with_one_invite_let_only_one_join()
    {
        var email = NewAddress("race");
        using var owner = await SignedInAsync(_owner);
        (await InviteAsync(owner, email, _cookRole)).StatusCode.ShouldBe(HttpStatusCode.Created);
        var token = InviteRows.TokenIn((await InviteRows.QueuedEmailAsync(sql, email)).Body);
        using var first = SignInRows.Browser(_api, _host);
        using var second = SignInRows.Browser(_api, _host);
        await first.GetAsync("/api/auth/csrf-token", TestContext.Current.CancellationToken);
        await second.GetAsync("/api/auth/csrf-token", TestContext.Current.CancellationToken);

        var answers = await Task.WhenAll(
            PostAsync(first, "/api/auth/invites/accept", new { token, password = SignInRows.NewPassword() }),
            PostAsync(second, "/api/auth/invites/accept", new { token, password = SignInRows.NewPassword() }));

        answers.Count(answer => answer.StatusCode == HttpStatusCode.NoContent).ShouldBe(1);
        answers.Single(answer => answer.StatusCode != HttpStatusCode.NoContent).StatusCode
            .ShouldBeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.Unauthorized);
        (await InviteRows.AccountCountAsync(sql, email)).ShouldBe(1);
    }

    [Fact]
    public async Task A_locked_account_cant_accept_even_with_its_password()
    {
        var email = NewAddress("locked");
        var userId = await SignInRows.AddAccountAsync(sql, email, _password);
        await SignInRows.LockOutAsync(sql, userId);
        using var owner = await SignedInAsync(_owner);
        (await InviteAsync(owner, email, _cookRole)).StatusCode.ShouldBe(HttpStatusCode.Created);
        var token = InviteRows.TokenIn((await InviteRows.QueuedEmailAsync(sql, email)).Body);

        using var accepted = await PostAsync(SignInRows.Browser(_api, _host), "/api/auth/invites/accept", new { token, password = _password });

        await ShouldBeProblemAsync(accepted, HttpStatusCode.Unauthorized, "auth.sign_in_failed");
        (await SignInRows.LockoutAsync(sql, userId)).AccessFailedCount.ShouldBe(0);
    }

    [Fact]
    public async Task A_database_that_doesnt_answer_isnt_a_dead_invite()
    {
        using var owner = await SignedInAsync(_owner);
        var email = NewAddress("cook");
        (await InviteAsync(owner, email, _cookRole)).StatusCode.ShouldBe(HttpStatusCode.Created);
        var body = new { token = InviteRows.TokenIn((await InviteRows.QueuedEmailAsync(sql, email)).Body), password = _password };
        using var browser = SignInRows.Browser(_api, _host);
        await using (var connection = await sql.OpenAsync(DbLogin.Migrator))
        await using (var transaction = (SqlTransaction)await connection.BeginTransactionAsync(TestContext.Current.CancellationToken))
        {
            await using var hold = new SqlCommand("UPDATE [app].Invite SET Email = Email", connection, transaction);
            await hold.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);

            using var during = await PostAsync(browser, "/api/auth/invites/accept", body);

            during.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        }

        (await PostAsync(browser, "/api/auth/invites/accept", body)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Wrong_passwords_on_accept_count_toward_lockout()
    {
        var email = NewAddress("guess");
        var userId = await SignInRows.AddAccountAsync(sql, email, _password);
        using var owner = await SignedInAsync(_owner);
        (await InviteAsync(owner, email, _cookRole)).StatusCode.ShouldBe(HttpStatusCode.Created);
        var token = InviteRows.TokenIn((await InviteRows.QueuedEmailAsync(sql, email)).Body);
        using var browser = SignInRows.Browser(_api, _host);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            (await PostAsync(browser, "/api/auth/invites/accept", new { token, password = SignInRows.NewPassword() }))
                .StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        (await SignInRows.LockoutAsync(sql, userId)).LockoutEnd.ShouldNotBeNull();
        (await PostAsync(browser, "/api/auth/invites/accept", new { token, password = _password })).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_new_invite_after_one_expired_replaces_it_and_its_member()
    {
        var email = NewAddress("again");
        using var owner = await SignedInAsync(_owner);
        (await InviteAsync(owner, email, _cookRole)).StatusCode.ShouldBe(HttpStatusCode.Created);
        var oldToken = InviteRows.TokenIn((await InviteRows.QueuedEmailAsync(sql, email)).Body);
        _time.Advance(TimeSpan.FromDays(8));
        using var later = await SignedInAsync(_owner);

        (await InviteAsync(later, email, _cookRole)).StatusCode.ShouldBe(HttpStatusCode.Created);

        (await InviteRows.MemberCountAsync(sql, _tenant, "New starter")).ShouldBe(1);
        var tokens = await InviteRows.QueuedTokensAsync(sql, email);
        tokens.Count.ShouldBe(2);
        var newToken = tokens.Single(token => token != oldToken);
        (await PostAsync(SignInRows.Browser(_api, _host), "/api/auth/invites/accept", new { token = newToken, password = SignInRows.NewPassword() }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Invites_sent_at_once_after_one_expired_create_one_and_answer_the_rest_as_pending()
    {
        var email = NewAddress("race");
        using var owner = await SignedInAsync(_owner);
        (await InviteAsync(owner, email, _cookRole)).StatusCode.ShouldBe(HttpStatusCode.Created);
        _time.Advance(TimeSpan.FromDays(8));
        var browsers = new List<HttpClient>();
        for (var i = 0; i < 4; i++)
        {
            browsers.Add(await SignedInAsync(_owner));
        }

        var responses = await Task.WhenAll(browsers.Select(browser => InviteAsync(browser, email, _cookRole)));

        responses.Count(response => response.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        responses.Where(response => response.StatusCode != HttpStatusCode.Created).Select(response => response.StatusCode)
            .ShouldAllBe(status => status == HttpStatusCode.Conflict);
        (await InviteRows.MemberCountAsync(sql, _tenant, "New starter")).ShouldBe(1);
        foreach (var browser in browsers)
        {
            browser.Dispose();
        }
    }

    [Fact]
    public async Task An_unknown_role_or_store_is_rejected_and_stores_beyond_the_inviters_are_refused()
    {
        var storeManager = SignInRows.NewEmail("store-manager");
        var managerId = await SignInRows.AddAccountAsync(sql, storeManager, _password);
        await TenantRows.AddStoreAsync(sql, _tenant, "main");
        var membershipId = await SignInRows.AddMemberWithRoleAsync(sql, _tenant, managerId, null, Permissions.Staff.Write, Permissions.Orders.Read);
        await InviteRows.LimitToFirstStoreAsync(sql, _tenant, membershipId);
        using var owner = await SignedInAsync(_owner);
        using var manager = await SignedInAsync(storeManager);

        await ShouldBeProblemAsync(await InviteAsync(owner, NewAddress("no-role"), Guid.NewGuid()), HttpStatusCode.BadRequest, "request.rejected");
        await ShouldBeProblemAsync(
            await PostAsync(owner, "/api/backoffice/staff/invites", new { email = NewAddress("no-store"), displayName = "X", roleId = _cookRole, storeIds = new[] { Guid.NewGuid() } }),
            HttpStatusCode.BadRequest,
            "request.rejected");
        await ShouldBeProblemAsync(await InviteAsync(manager, NewAddress("everywhere"), _cookRole), HttpStatusCode.Forbidden, "permission.grant_refused");
    }

    [Fact]
    public async Task Null_for_the_stores_is_a_validation_problem()
    {
        using var owner = await SignedInAsync(_owner);

        using var refused = await PostAsync(
            owner,
            "/api/backoffice/staff/invites",
            new { email = NewAddress("null-stores"), displayName = "X", roleId = _cookRole, allStores = true, storeIds = (Guid[]?)null });

        await ShouldBeProblemAsync(refused, HttpStatusCode.BadRequest, "request.invalid");
    }

    [Fact]
    public async Task An_invite_needs_every_store_or_some_stores_and_not_neither()
    {
        using var owner = await SignedInAsync(_owner);

        using var neither = await PostAsync(owner, "/api/backoffice/staff/invites", new { email = NewAddress("nowhere"), displayName = "X", roleId = _cookRole, allStores = false });

        await ShouldBeProblemAsync(neither, HttpStatusCode.BadRequest, "request.rejected");
        (await InviteRows.MemberCountAsync(sql, _tenant, "X")).ShouldBe(0);
    }

    [Theory]
    [InlineData("bob-{0}@bean.test ", "New starter", "Email")]
    [InlineData("Bob <bob-{0}@bean.test>", "New starter", "Email")]
    [InlineData("bob-{0}@bean.test", "First line\nSecond line", "DisplayName")]
    public async Task An_email_or_name_that_cant_go_in_an_email_is_a_validation_problem(string email, string displayName, string field)
    {
        using var owner = await SignedInAsync(_owner);

        using var refused = await PostAsync(owner, "/api/backoffice/staff/invites", new
        {
            email = string.Format(System.Globalization.CultureInfo.InvariantCulture, email, Guid.NewGuid().ToString("N")),
            displayName,
            roleId = _cookRole,
            allStores = true,
        });

        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await refused.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken))
            .GetProperty("errors").TryGetProperty(field, out _).ShouldBeTrue();
    }

    [Fact]
    public async Task An_inviter_with_a_long_name_still_sends_an_invite_with_a_subject_that_fits()
    {
        var inviter = SignInRows.NewEmail("long-name");
        var membership = await SignInRows.AddMemberWithRoleAsync(
            sql, _tenant, await SignInRows.AddAccountAsync(sql, inviter, _password), null, Permissions.Staff.Write, Permissions.Orders.Read);
        await using (var connection = await sql.OpenAsync(DbLogin.Migrator))
        await using (var command = new SqlCommand("UPDATE app.Membership SET DisplayName = REPLICATE(N'A', 200) WHERE Id = @id", connection))
        {
            command.Parameters.AddWithValue("@id", membership);
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        var email = NewAddress("long");
        using var browser = await SignedInAsync(inviter);
        (await InviteAsync(browser, email, _cookRole)).StatusCode.ShouldBe(HttpStatusCode.Created);

        await using var read = await sql.OpenAsync(DbLogin.Jobs);
        await using var subject = new SqlCommand("SELECT Subject FROM ops.OutgoingEmail WHERE [To] = @to", read);
        subject.Parameters.AddWithValue("@to", email);
        var sent = (string)(await subject.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
        sent.Length.ShouldBeLessThanOrEqualTo(200);
        sent.ShouldEndWith("… invited you to join their team");
    }

    [Fact]
    public async Task Joining_forgets_the_cached_answer_that_the_account_isnt_a_member()
    {
        var email = NewAddress("cached");
        var userId = await SignInRows.AddAccountAsync(sql, email, _password);
        await SignInRows.AddMemberAsync(sql, _otherTenant, userId);
        var cache = _api.Services.GetRequiredService<Demo.Data.Access.IMemberAccessCache>();
        (await cache.GetAsync(_tenant, userId, TestContext.Current.CancellationToken)).ShouldBeNull();
        using var owner = await SignedInAsync(_owner);
        (await InviteAsync(owner, email, _cookRole)).StatusCode.ShouldBe(HttpStatusCode.Created);
        var token = InviteRows.TokenIn((await InviteRows.QueuedEmailAsync(sql, email)).Body);

        using var accepted = await PostAsync(SignInRows.Browser(_api, _host), "/api/auth/invites/accept", new { token, password = _password });

        accepted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await cache.GetAsync(_tenant, userId, TestContext.Current.CancellationToken)).ShouldNotBeNull();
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

    public static async Task<List<string>> QueuedTokensAsync(SqlServerFixture sql, string to)
    {
        await using var connection = await sql.OpenAsync(DbLogin.Jobs);
        await using var command = new SqlCommand("SELECT TextBody FROM ops.OutgoingEmail WHERE [To] = @to", connection);
        command.Parameters.AddWithValue("@to", to);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var tokens = new List<string>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            tokens.Add(TokenIn(reader.GetString(0)));
        }

        return tokens;
    }

    public static async Task<int> AccountCountAsync(SqlServerFixture sql, string email)
    {
        await using var connection = await sql.OpenAsync(DbLogin.Jobs);
        await using var command = new SqlCommand("SELECT COUNT(*) FROM [identity].[User] WHERE Email = @email", connection);
        command.Parameters.AddWithValue("@email", email);
        return (int)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    /// <summary>Live (not removed) members with this name.</summary>
    public static async Task<int> MemberCountAsync(SqlServerFixture sql, Guid tenantId, string displayName)
    {
        await using var connection = await sql.OpenAsync(DbLogin.Jobs);
        await using var command = new SqlCommand(
            "SELECT COUNT(*) FROM app.Membership WHERE TenantId = @tenant AND DisplayName = @name AND ArchivedAtUtc IS NULL", connection);
        command.Parameters.AddWithValue("@tenant", tenantId);
        command.Parameters.AddWithValue("@name", displayName);
        return (int)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    /// <summary>Makes the member work only in the tenant's first store.</summary>
    public static async Task LimitToFirstStoreAsync(SqlServerFixture sql, Guid tenantId, Guid membershipId)
    {
        await using var connection = await sql.OpenAsync(DbLogin.Jobs);
        await using var command = new SqlCommand("""
            UPDATE app.Membership SET AllStores = 0 WHERE Id = @member;
            INSERT INTO app.MembershipStore (TenantId, MembershipId, StoreId)
            SELECT TOP 1 @tenant, @member, Id FROM app.Store WHERE TenantId = @tenant;
            """, connection);
        command.Parameters.AddWithValue("@tenant", tenantId);
        command.Parameters.AddWithValue("@member", membershipId);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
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
