using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Api.Auth;
using Demo.Data;
using Demo.Data.Audit;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.PlatformAuth;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Access;
using Demo.Platform.Audit;
using Demo.Platform.Errors;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.PlatformUsers;

/// <summary>
/// People across tenants (D1.2g): find an account by email, lock, unlock, reset MFA and sign out everywhere, and each
/// tenant's Owners, with at least one always kept (D1.3d), step-up where D7.3 (3) asks, demo personas and shared tenants
/// protected (D21.1 (7), D1.2m), and every change audited on the right chain.
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class PlatformUsersTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Users = "/api/platform/users";

    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    private readonly string _password = SignInRows.NewPassword();
    private WebApplicationFactory<Program> _api = null!;
    private HttpClient _admin = null!;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _api = sql.Api.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Demo:Enabled", "true");
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(_time));
        });
        var email = SignInRows.NewEmail("staff");
        var staff = await PlatformRows.AddStaffAsync(sql, email, _password);
        var (key, _) = await PlatformRows.AddMfaAsync(sql, staff);
        _admin = PlatformRows.Browser(_api);
        await PlatformRows.SignedInAsync(_admin, email, _password, SignInRows.CodeFor(key, _time.GetUtcNow()));
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _api.DisposeAsync();
    }

    [Fact]
    public async Task Finding_an_account_by_its_whole_email_lists_its_memberships_in_every_tenant()
    {
        var harbor = await TenantAsync("harbor-find");
        var pier = await TenantAsync("pier-find");
        var email = SignInRows.NewEmail("cook");
        var user = await SignInRows.AddAccountAsync(sql, email, _password);
        await AddMemberAsync(harbor.Id, user, SystemRoleKeys.Manager, "Sam");
        await AddMemberAsync(pier.Id, user, SystemRoleKeys.Owner, "Sam P");

        using var found = await _admin.GetAsync($"{Users}?email={Uri.EscapeDataString(email.ToUpperInvariant())}", Token);

        found.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await BodyAsync(found);
        body.GetProperty("id").GetGuid().ShouldBe(user);
        body.GetProperty("email").GetString().ShouldBe(email);
        body.GetProperty("isLocked").GetBoolean().ShouldBeFalse();
        var memberships = body.GetProperty("memberships").EnumerateArray().ToList();
        memberships.Select(row => row.GetProperty("tenantSlug").GetString()).ShouldBe(["harbor-find", "pier-find"]);
        memberships.Select(row => row.GetProperty("isOwner").GetBoolean()).ShouldBe([false, true]);
        memberships[1].GetProperty("tenantId").GetGuid().ShouldBe(pier.Id);
    }

    [Theory]
    [InlineData("cook")]
    [InlineData("nobody@example.test")]
    public async Task Finding_needs_the_whole_address_of_an_account(string email)
    {
        await SignInRows.AddAccountAsync(sql, SignInRows.NewEmail("cook"), _password);

        using var found = await _admin.GetAsync($"{Users}?email={Uri.EscapeDataString(email)}", Token);

        await ProblemResponse.ShouldBeAsync(found, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
    }

    [Fact]
    public async Task Finding_without_an_email_is_refused()
    {
        using var found = await _admin.GetAsync(Users, Token);

        await ProblemResponse.ShouldBeAsync(found, HttpStatusCode.BadRequest, ErrorCatalogue.ValidationFailed.Code);
    }

    [Fact]
    public async Task Users_and_members_need_platform_staff()
    {
        var tenant = await TenantAsync("harbor-anon");
        using var anonymous = PlatformRows.Browser(_api);

        using var find = await anonymous.GetAsync($"{Users}?email=a%40b.test", Token);
        using var members = await anonymous.GetAsync(MembersPath(tenant.Id), Token);

        find.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        members.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Locking_ends_every_session_and_refuses_sign_in_until_unlocked()
    {
        var (harbor, pier, email, user) = await MemberOfTwoAsync("lock");
        await SignInEverywhereAsync(email, harbor, pier);

        using var locked = await _admin.PostAsync($"{Users}/{user}/lock", null, Token);

        locked.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(locked)).GetProperty("isLocked").GetBoolean().ShouldBeTrue();
        (await SignInRows.SessionRowsAsync(sql)).ShouldAllBe(row => row.RevokedAtUtc != null);
        using (var refused = await SignInRows.SignInAsync(SignInRows.Browser(_api, harbor.Host), email, _password))
        {
            refused.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        using var unlocked = await _admin.PostAsync($"{Users}/{user}/unlock", null, Token);

        unlocked.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(unlocked)).GetProperty("isLocked").GetBoolean().ShouldBeFalse();
        (await SignInRows.LockoutAsync(sql, user)).ShouldBe((null, 0));
        await SignInRows.SignedInAsync(SignInRows.Browser(_api, harbor.Host), email, _password);
        (await PlatformEntriesAsync(user)).Select(entry => entry.Action).ShouldBe(["user.locked", "user.unlocked"]);
    }

    [Fact]
    public async Task Unlocking_ends_a_lock_from_failed_sign_ins()
    {
        var (harbor, _, email, user) = await MemberOfTwoAsync("failed");
        await SignInRows.SetLockoutEndAsync(sql, user, _time.GetUtcNow().AddMinutes(15));

        using var unlocked = await _admin.PostAsync($"{Users}/{user}/unlock", null, Token);

        unlocked.StatusCode.ShouldBe(HttpStatusCode.OK);
        await SignInRows.SignedInAsync(SignInRows.Browser(_api, harbor.Host), email, _password);
    }

    [Fact]
    public async Task Resetting_MFA_removes_every_method_and_ends_every_session()
    {
        var (harbor, pier, email, user) = await MemberOfTwoAsync("mfa");
        await SignInRows.AddAuthenticatorAsync(sql, user);
        await SignInRows.AddRecoveryCodesAsync(sql, user);
        await AddPasskeyAsync(user);
        await SignInEverywhereAsync(email, harbor, pier);

        using var reset = await _admin.PostAsync($"{Users}/{user}/reset-mfa", null, Token);

        reset.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(reset)).GetProperty("mfaEnabled").GetBoolean().ShouldBeFalse();
        (await SignInRows.TwoFactorEnabledAsync(sql, user)).ShouldBeFalse();
        (await CountAsync("SELECT COUNT(*) FROM [identity].[UserToken] WHERE UserId = @id", user)).ShouldBe(0);
        (await CountAsync("SELECT COUNT(*) FROM [identity].[UserPasskey] WHERE UserId = @id", user)).ShouldBe(0);
        (await SignInRows.SessionRowsAsync(sql)).ShouldAllBe(row => row.RevokedAtUtc != null);
        (await PlatformEntriesAsync(user)).ShouldHaveSingleItem().Action.ShouldBe("user.mfa_reset");
    }

    [Fact]
    public async Task Signing_out_ends_sessions_in_every_tenant()
    {
        var (harbor, pier, email, user) = await MemberOfTwoAsync("out");
        await SignInEverywhereAsync(email, harbor, pier);

        using var signedOut = await _admin.PostAsync($"{Users}/{user}/sign-out", null, Token);

        signedOut.StatusCode.ShouldBe(HttpStatusCode.OK);
        var sessions = await SignInRows.SessionRowsAsync(sql);
        sessions.Select(row => row.TenantId).ShouldBe([harbor.Id, pier.Id], ignoreOrder: true);
        sessions.ShouldAllBe(row => row.RevokedAtUtc != null);
        var entry = (await PlatformEntriesAsync(user)).ShouldHaveSingleItem();
        entry.Action.ShouldBe("user.signed_out_by_staff");
        entry.ActorType.ShouldBe(ActorType.PlatformStaff);
        JsonDocument.Parse(entry.Changes!).RootElement.GetProperty("rows").GetInt32().ShouldBe(2);
    }

    [Theory]
    [InlineData("reset-mfa")]
    [InlineData("sign-out")]
    public async Task Resetting_MFA_and_signing_out_need_MFA_in_the_last_5_minutes(string action)
    {
        var (_, _, _, user) = await MemberOfTwoAsync("stale");
        _time.Advance(TimeSpan.FromMinutes(6));

        using var response = await _admin.PostAsync($"{Users}/{user}/{action}", null, Token);

        await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.Forbidden, ErrorCatalogue.StepUpRequired.Code);
    }

    [Fact]
    public async Task Locking_and_unlocking_need_no_step_up()
    {
        var (_, _, _, user) = await MemberOfTwoAsync("nostep");
        _time.Advance(TimeSpan.FromMinutes(6));

        using var locked = await _admin.PostAsync($"{Users}/{user}/lock", null, Token);

        using var unlocked = await _admin.PostAsync($"{Users}/{user}/unlock", null, Token);

        locked.StatusCode.ShouldBe(HttpStatusCode.OK);
        unlocked.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("lock")]
    [InlineData("unlock")]
    [InlineData("reset-mfa")]
    [InlineData("sign-out")]
    public async Task Demo_personas_are_left_alone(string action)
    {
        var user = await SignInRows.AddAccountAsync(sql, SignInRows.NewEmail("persona"), null);
        await SignInRows.MakeDemoPersonaAsync(sql, user);

        using var response = await _admin.PostAsync($"{Users}/{user}/{action}", null, Token);

        await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked.Code);
        (await PlatformEntriesAsync(user)).ShouldBeEmpty();
    }

    [Fact]
    public async Task An_unknown_account_is_not_found()
    {
        using var response = await _admin.PostAsync($"{Users}/{Guid.NewGuid()}/lock", null, Token);

        await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
    }

    [Fact]
    public async Task Demo_admins_see_only_demo_personas_and_change_nothing()
    {
        var tenant = await TenantAsync("harbor-demo");
        var personaEmail = SignInRows.NewEmail("persona");
        var persona = await SignInRows.AddAccountAsync(sql, personaEmail, null);
        await SignInRows.MakeDemoPersonaAsync(sql, persona);
        await AddMemberAsync(tenant.Id, persona, SystemRoleKeys.Owner, "Persona");
        var personEmail = SignInRows.NewEmail("person");
        var person = await SignInRows.AddAccountAsync(sql, personEmail, _password);
        var personMember = await AddMemberAsync(tenant.Id, person, SystemRoleKeys.Owner, "Person");
        using var demo = PlatformRows.Browser(_api);
        (await demo.PostAsync("/api/platform/auth/demo", null, Token)).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var findPersona = await demo.GetAsync($"{Users}?email={Uri.EscapeDataString(personaEmail)}", Token);
        using var findPerson = await demo.GetAsync($"{Users}?email={Uri.EscapeDataString(personEmail)}", Token);
        using var members = await demo.GetAsync(MembersPath(tenant.Id), Token);
        using var invite = await demo.PostAsJsonAsync(OwnersPath(tenant.Id), new { email = SignInRows.NewEmail("new"), displayName = "New" }, Token);
        using var remove = await demo.DeleteAsync($"{OwnersPath(tenant.Id)}/{personMember}", Token);

        findPersona.StatusCode.ShouldBe(HttpStatusCode.OK);
        await ProblemResponse.ShouldBeAsync(findPerson, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
        (await BodyAsync(members)).GetProperty("members").EnumerateArray().Select(row => row.GetProperty("displayName").GetString())
            .ShouldBe(["Persona"]);
        foreach (var action in (string[])["lock", "unlock", "reset-mfa", "sign-out"])
        {
            using var refused = await demo.PostAsync($"{Users}/{person}/{action}", null, Token);
            await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked.Code);
        }

        using var transfer = await demo.PostAsJsonAsync(
            $"/api/platform/tenants/{tenant.Id}/ownership", new { fromMembershipId = personMember, toMembershipId = personMember }, Token);
        await ProblemResponse.ShouldBeAsync(transfer, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked.Code);
        await ProblemResponse.ShouldBeAsync(invite, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked.Code);
        await ProblemResponse.ShouldBeAsync(remove, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked.Code);
    }

    [Fact]
    public async Task A_tenants_members_are_listed_Owners_first_with_invites()
    {
        var tenant = await TenantAsync("harbor-list");
        await AddMemberAsync(tenant.Id, await SignInRows.AddAccountAsync(sql, SignInRows.NewEmail("anna"), _password), SystemRoleKeys.Manager, "Anna");
        await AddMemberAsync(tenant.Id, await SignInRows.AddAccountAsync(sql, SignInRows.NewEmail("zed"), _password), SystemRoleKeys.Owner, "Zed");
        var invitedEmail = SignInRows.NewEmail("ivy");
        (await InviteOwnerAsync(tenant.Id, invitedEmail, "Ivy")).StatusCode.ShouldBe(HttpStatusCode.Created);

        var members = await MembersAsync(tenant.Id);

        members.Select(row => row.GetProperty("displayName").GetString()).ShouldBe(["Ivy", "Zed", "Anna"]);
        members[0].GetProperty("status").GetString().ShouldBe("invited");
        members[0].GetProperty("email").GetString().ShouldBe(invitedEmail);
        members[0].TryGetProperty("userId", out var userId).ShouldBeTrue();
        userId.ValueKind.ShouldBe(JsonValueKind.Null);
        members[1].GetProperty("status").GetString().ShouldBe("active");
        members[2].GetProperty("isOwner").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task An_unknown_tenant_has_no_members()
    {
        using var members = await _admin.GetAsync(MembersPath(Guid.NewGuid()), Token);

        await ProblemResponse.ShouldBeAsync(members, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
    }

    [Fact]
    public async Task Inviting_an_Owner_emails_a_link_to_the_tenants_own_site()
    {
        var tenant = await TenantAsync("harbor-invite");
        var email = SignInRows.NewEmail("owner");

        using var invited = await InviteOwnerAsync(tenant.Id, email, "New Owner");

        invited.StatusCode.ShouldBe(HttpStatusCode.Created);
        var member = await BodyAsync(invited);
        member.GetProperty("isOwner").GetBoolean().ShouldBeTrue();
        member.GetProperty("status").GetString().ShouldBe("invited");
        var mail = await InviteRows.QueuedEmailAsync(sql, email);
        mail.Body.ShouldContain($"https://{tenant.Host}/manage/accept-invite#token=");
        var entries = await TenantEntriesAsync(tenant.Id);
        entries.ShouldContain(entry => entry.Action == "member.owner_invited" && entry.ActorType == ActorType.PlatformStaff
            && entry.EntityKey == member.GetProperty("membershipId").GetGuid().ToString("D"));
        var recorded = entries.Single(entry => entry.EntityType == nameof(Invite)).Changes.ShouldNotBeNull();
        recorded.ShouldContain(nameof(Invite.Email));
        recorded.ShouldNotContain(email, Case.Insensitive);
        (await VerifyAllAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task An_Owner_invite_follows_the_invite_rules()
    {
        var tenant = await TenantAsync("harbor-again");
        var email = SignInRows.NewEmail("twice");
        var member = SignInRows.NewEmail("member");
        await AddMemberAsync(tenant.Id, await SignInRows.AddAccountAsync(sql, member, _password), SystemRoleKeys.Manager, "Member");
        (await InviteOwnerAsync(tenant.Id, email, "Twice")).StatusCode.ShouldBe(HttpStatusCode.Created);

        using var again = await InviteOwnerAsync(tenant.Id, email, "Twice");
        using var existing = await InviteOwnerAsync(tenant.Id, member, "Member");
        using var invalid = await InviteOwnerAsync(tenant.Id, "Name <a@b.test>", "Name");

        await ProblemResponse.ShouldBeAsync(again, HttpStatusCode.Conflict, ErrorCatalogue.InvitePending.Code);
        await ProblemResponse.ShouldBeAsync(existing, HttpStatusCode.Conflict, ErrorCatalogue.InviteAlreadyMember.Code);
        await ProblemResponse.ShouldBeAsync(invalid, HttpStatusCode.BadRequest, ErrorCatalogue.ValidationFailed.Code);
    }

    [Fact]
    public async Task A_shared_demo_restaurant_keeps_its_Owners()
    {
        var tenant = await TenantAsync("harbor-seeded");
        var owner = await AddMemberAsync(tenant.Id, await SignInRows.AddAccountAsync(sql, SignInRows.NewEmail("o"), _password), SystemRoleKeys.Owner, "O");
        var manager = await AddMemberAsync(tenant.Id, await SignInRows.AddAccountAsync(sql, SignInRows.NewEmail("m"), _password), SystemRoleKeys.Manager, "M");
        await TenantRows.MarkSeededAsync(sql, tenant.Id);

        using var invite = await InviteOwnerAsync(tenant.Id, SignInRows.NewEmail("new"), "New");
        using var transfer = await TransferAsync(tenant.Id, owner, manager);
        using var remove = await _admin.DeleteAsync($"{OwnersPath(tenant.Id)}/{owner}", Token);

        await ProblemResponse.ShouldBeAsync(invite, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked.Code);
        await ProblemResponse.ShouldBeAsync(transfer, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked.Code);
        await ProblemResponse.ShouldBeAsync(remove, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked.Code);
    }

    [Fact]
    public async Task Transferring_ownership_makes_the_member_an_Owner_and_the_Owner_a_Manager()
    {
        var tenant = await TenantAsync("harbor-transfer");
        var owner = await AddMemberAsync(tenant.Id, await SignInRows.AddAccountAsync(sql, SignInRows.NewEmail("o"), _password), SystemRoleKeys.Owner, "Olive");
        var manager = await AddMemberAsync(tenant.Id, await SignInRows.AddAccountAsync(sql, SignInRows.NewEmail("m"), _password), SystemRoleKeys.Manager, "Mo");

        using var transferred = await TransferAsync(tenant.Id, owner, manager);

        transferred.StatusCode.ShouldBe(HttpStatusCode.OK);
        var members = (await BodyAsync(transferred)).GetProperty("members").EnumerateArray()
            .ToDictionary(row => row.GetProperty("displayName").GetString()!, row => row.GetProperty("role").GetString());
        members["Mo"].ShouldBe("Owner");
        members["Olive"].ShouldBe("Manager");
        (await TenantEntriesAsync(tenant.Id)).ShouldContain(entry => entry.Action == "member.ownership_transferred"
            && entry.EntityKey == manager.ToString("D"));
        (await VerifyAllAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_transfer_changes_what_both_may_do_at_once()
    {
        var tenant = await TenantAsync("harbor-access");
        var (oldOwner, newOwner) = (SignInRows.NewEmail("o"), SignInRows.NewEmail("m"));
        var from = await AddMemberAsync(tenant.Id, await SignInRows.AddAccountAsync(sql, oldOwner, _password), SystemRoleKeys.Owner, "Olive");
        var to = await AddMemberAsync(
            tenant.Id, await SignInRows.AddAccountAsync(sql, newOwner, _password), SystemRoleKeys.Manager, "Mo", allStores: false);
        using var olive = SignInRows.Browser(_api, tenant.Host);
        using var mo = SignInRows.Browser(_api, tenant.Host);
        await SignInRows.SignedInAsync(olive, oldOwner, _password);
        await SignInRows.SignedInAsync(mo, newOwner, _password);
        (await AccessAsync(olive)).ShouldBe(("Owner", true));
        (await AccessAsync(mo)).ShouldBe(("Manager", false));

        (await TransferAsync(tenant.Id, from, to)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await AccessAsync(olive)).ShouldBe(("Manager", true));
        (await AccessAsync(mo)).ShouldBe(("Owner", true));
    }

    [Fact]
    public async Task Ownership_moves_only_from_an_Owner_to_someone_who_has_joined()
    {
        var tenant = await TenantAsync("harbor-refuse");
        var owner = await AddMemberAsync(tenant.Id, await SignInRows.AddAccountAsync(sql, SignInRows.NewEmail("o"), _password), SystemRoleKeys.Owner, "O");
        var manager = await AddMemberAsync(tenant.Id, await SignInRows.AddAccountAsync(sql, SignInRows.NewEmail("m"), _password), SystemRoleKeys.Manager, "M");
        var invited = (await BodyAsync(await InviteOwnerAsync(tenant.Id, SignInRows.NewEmail("i"), "I"))).GetProperty("membershipId").GetGuid();

        using var toInvited = await TransferAsync(tenant.Id, owner, invited);
        using var fromInvited = await TransferAsync(tenant.Id, invited, manager);
        using var fromManager = await TransferAsync(tenant.Id, manager, owner);
        using var toSelf = await TransferAsync(tenant.Id, owner, owner);
        using var unknown = await TransferAsync(tenant.Id, owner, Guid.NewGuid());

        await ProblemResponse.ShouldBeAsync(toInvited, HttpStatusCode.Conflict, ErrorCatalogue.MemberOwnershipRefused.Code);
        await ProblemResponse.ShouldBeAsync(fromInvited, HttpStatusCode.Conflict, ErrorCatalogue.MemberOwnershipRefused.Code);
        await ProblemResponse.ShouldBeAsync(fromManager, HttpStatusCode.Conflict, ErrorCatalogue.MemberOwnershipRefused.Code);
        await ProblemResponse.ShouldBeAsync(toSelf, HttpStatusCode.Conflict, ErrorCatalogue.MemberOwnershipRefused.Code);
        await ProblemResponse.ShouldBeAsync(unknown, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
        (await MembersAsync(tenant.Id)).Single(row => row.GetProperty("membershipId").GetGuid() == manager)
            .GetProperty("isOwner").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Transferring_ownership_needs_MFA_in_the_last_5_minutes()
    {
        var tenant = await TenantAsync("harbor-stale");
        var owner = await AddMemberAsync(tenant.Id, await SignInRows.AddAccountAsync(sql, SignInRows.NewEmail("o"), _password), SystemRoleKeys.Owner, "O");
        var manager = await AddMemberAsync(tenant.Id, await SignInRows.AddAccountAsync(sql, SignInRows.NewEmail("m"), _password), SystemRoleKeys.Manager, "M");
        _time.Advance(TimeSpan.FromMinutes(6));

        using var transfer = await TransferAsync(tenant.Id, owner, manager);

        await ProblemResponse.ShouldBeAsync(transfer, HttpStatusCode.Forbidden, ErrorCatalogue.StepUpRequired.Code);
    }

    [Fact]
    public async Task The_last_Owner_who_has_joined_stays()
    {
        var tenant = await TenantAsync("harbor-last");
        var owner = await AddMemberAsync(tenant.Id, await SignInRows.AddAccountAsync(sql, SignInRows.NewEmail("o"), _password), SystemRoleKeys.Owner, "O");
        (await InviteOwnerAsync(tenant.Id, SignInRows.NewEmail("i"), "Invited")).StatusCode.ShouldBe(HttpStatusCode.Created);

        using var removed = await _admin.DeleteAsync($"{OwnersPath(tenant.Id)}/{owner}", Token);

        await ProblemResponse.ShouldBeAsync(removed, HttpStatusCode.Conflict, ErrorCatalogue.MemberLastOwner.Code);
        (await MembersAsync(tenant.Id)).ShouldContain(row => row.GetProperty("membershipId").GetGuid() == owner);
    }

    [Fact]
    public async Task The_last_Owner_who_can_sign_in_stays_while_the_other_is_locked()
    {
        var tenant = await TenantAsync("harbor-locked");
        var lockedUser = await SignInRows.AddAccountAsync(sql, SignInRows.NewEmail("a"), _password);
        var locked = await AddMemberAsync(tenant.Id, lockedUser, SystemRoleKeys.Owner, "A");
        var open = await AddMemberAsync(tenant.Id, await SignInRows.AddAccountAsync(sql, SignInRows.NewEmail("b"), _password), SystemRoleKeys.Owner, "B");
        using var locking = await _admin.PostAsync($"{Users}/{lockedUser}/lock", null, Token);

        using var removed = await _admin.DeleteAsync($"{OwnersPath(tenant.Id)}/{open}", Token);
        using var removedLocked = await _admin.DeleteAsync($"{OwnersPath(tenant.Id)}/{locked}", Token);

        await ProblemResponse.ShouldBeAsync(removed, HttpStatusCode.Conflict, ErrorCatalogue.MemberLastOwner.Code);
        removedLocked.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Of_Owners_who_are_all_locked_the_last_one_stays()
    {
        var tenant = await TenantAsync("harbor-all-locked");
        var user = await SignInRows.AddAccountAsync(sql, SignInRows.NewEmail("a"), _password);
        var owner = await AddMemberAsync(tenant.Id, user, SystemRoleKeys.Owner, "A");
        using var locking = await _admin.PostAsync($"{Users}/{user}/lock", null, Token);

        using var removed = await _admin.DeleteAsync($"{OwnersPath(tenant.Id)}/{owner}", Token);

        await ProblemResponse.ShouldBeAsync(removed, HttpStatusCode.Conflict, ErrorCatalogue.MemberLastOwner.Code);
    }

    [Fact]
    public async Task Ownership_doesnt_move_to_a_locked_account()
    {
        var tenant = await TenantAsync("harbor-to-locked");
        var owner = await AddMemberAsync(tenant.Id, await SignInRows.AddAccountAsync(sql, SignInRows.NewEmail("o"), _password), SystemRoleKeys.Owner, "O");
        var user = await SignInRows.AddAccountAsync(sql, SignInRows.NewEmail("m"), _password);
        var manager = await AddMemberAsync(tenant.Id, user, SystemRoleKeys.Manager, "M");
        using var locking = await _admin.PostAsync($"{Users}/{user}/lock", null, Token);

        using var transfer = await TransferAsync(tenant.Id, owner, manager);

        await ProblemResponse.ShouldBeAsync(transfer, HttpStatusCode.Conflict, ErrorCatalogue.MemberOwnershipRefused.Code);
    }

    [Theory]
    [InlineData("lock")]
    [InlineData("unlock")]
    [InlineData("reset-mfa")]
    [InlineData("sign-out")]
    public async Task A_change_to_an_account_waits_for_its_sign_in_under_way(string action)
    {
        var user = await SignInRows.AddAccountAsync(sql, SignInRows.NewEmail("cook"), _password);
        Task<HttpResponseMessage> change;
        using (await _api.Services.GetRequiredService<SignInAttemptLock>().AcquireAsync(SignInAttemptLock.ForUser(user), Token))
        {
            change = _admin.PostAsync($"{Users}/{user}/{action}", null, Token);
            (await Task.WhenAny(change, Task.Delay(TimeSpan.FromSeconds(3), Token))).ShouldNotBe(change);
        }

        using var response = await change;
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Two_Owners_removed_at_once_leave_one()
    {
        var tenant = await TenantAsync("harbor-race");
        var first = await AddMemberAsync(tenant.Id, await SignInRows.AddAccountAsync(sql, SignInRows.NewEmail("a"), _password), SystemRoleKeys.Owner, "A");
        var second = await AddMemberAsync(tenant.Id, await SignInRows.AddAccountAsync(sql, SignInRows.NewEmail("b"), _password), SystemRoleKeys.Owner, "B");

        var answers = await Task.WhenAll(
            _admin.DeleteAsync($"{OwnersPath(tenant.Id)}/{first}", Token), _admin.DeleteAsync($"{OwnersPath(tenant.Id)}/{second}", Token));

        answers.Select(answer => answer.StatusCode).ShouldBe([HttpStatusCode.NoContent, HttpStatusCode.Conflict], ignoreOrder: true);
        (await MembersAsync(tenant.Id)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task An_invite_withdrawn_twice_at_once_is_withdrawn_once()
    {
        var tenant = await TenantAsync("harbor-twice");
        var invited = (await BodyAsync(await InviteOwnerAsync(tenant.Id, SignInRows.NewEmail("i"), "I"))).GetProperty("membershipId").GetGuid();
        var path = $"{OwnersPath(tenant.Id)}/{invited}";

        var answers = await Task.WhenAll(_admin.DeleteAsync(path, Token), _admin.DeleteAsync(path, Token));

        answers.Count(answer => answer.StatusCode == HttpStatusCode.NoContent).ShouldBe(1);
        answers.Single(answer => answer.StatusCode != HttpStatusCode.NoContent).StatusCode
            .ShouldBeOneOf(HttpStatusCode.NotFound, HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task A_tenant_without_its_system_roles_and_menu_gets_them_with_its_first_Owner_invite()
    {
        var tenant = await TenantRows.AddPlacedTenantAsync(sql, "harbor-bare");
        await TenantRows.AddHostAsync(sql, tenant, "harbor-bare.demo.localhost");

        using var invited = await InviteOwnerAsync(tenant, SignInRows.NewEmail("o"), "O");

        invited.StatusCode.ShouldBe(HttpStatusCode.Created);
        await using var services = sql.CreateServices(TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenant);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        (await db.Menus.CountAsync(Token)).ShouldBe(1);
        (await db.TaxCategories.CountAsync(Token)).ShouldBe(3);
    }

    [Fact]
    public async Task Removing_an_Owner_ends_their_sessions_in_that_tenant_only()
    {
        var (harbor, pier, email, _) = await MemberOfTwoAsync("removed", SystemRoleKeys.Owner);
        await AddMemberAsync(harbor.Id, await SignInRows.AddAccountAsync(sql, SignInRows.NewEmail("stays"), _password), SystemRoleKeys.Owner, "Stays");
        await SignInEverywhereAsync(email, harbor, pier);
        var membership = (await MembersAsync(harbor.Id)).Single(row => row.GetProperty("email").GetString() == email)
            .GetProperty("membershipId").GetGuid();

        using var removed = await _admin.DeleteAsync($"{OwnersPath(harbor.Id)}/{membership}", Token);

        removed.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await MembersAsync(harbor.Id)).ShouldNotContain(row => row.GetProperty("membershipId").GetGuid() == membership);
        var sessions = await SignInRows.SessionRowsAsync(sql);
        sessions.Single(row => row.TenantId == harbor.Id).RevokedAtUtc.ShouldNotBeNull();
        sessions.Single(row => row.TenantId == pier.Id).RevokedAtUtc.ShouldBeNull();
        (await TenantEntriesAsync(harbor.Id)).ShouldContain(entry => entry.Action == "member.owner_removed");
        (await VerifyAllAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Removing_an_invited_Owner_withdraws_the_invite()
    {
        var tenant = await TenantAsync("harbor-withdraw");
        await AddMemberAsync(tenant.Id, await SignInRows.AddAccountAsync(sql, SignInRows.NewEmail("o"), _password), SystemRoleKeys.Owner, "O");
        var email = SignInRows.NewEmail("invited");
        var invited = (await BodyAsync(await InviteOwnerAsync(tenant.Id, email, "Invited"))).GetProperty("membershipId").GetGuid();

        using var removed = await _admin.DeleteAsync($"{OwnersPath(tenant.Id)}/{invited}", Token);

        removed.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await MembersAsync(tenant.Id)).ShouldNotContain(row => row.GetProperty("membershipId").GetGuid() == invited);
        (await CountAsync("SELECT COUNT(*) FROM app.Invite WHERE MembershipId = @id AND RevokedAtUtc IS NULL", invited, DbLogin.Jobs)).ShouldBe(0);
        (await InviteOwnerAsync(tenant.Id, email, "Invited")).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Removing_someone_who_isnt_an_Owner_is_not_found()
    {
        var tenant = await TenantAsync("harbor-notowner");
        var manager = await AddMemberAsync(tenant.Id, await SignInRows.AddAccountAsync(sql, SignInRows.NewEmail("m"), _password), SystemRoleKeys.Manager, "M");

        using var removed = await _admin.DeleteAsync($"{OwnersPath(tenant.Id)}/{manager}", Token);

        await ProblemResponse.ShouldBeAsync(removed, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
    }

    private async Task AddPasskeyAsync(Guid userId)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.TenantApi);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        db.UserPasskeys.Add(new IdentityUserPasskey<Guid>
        {
            UserId = userId,
            CredentialId = Guid.NewGuid().ToByteArray(),
            Data = new IdentityPasskeyData { PublicKey = [1], AttestationObject = [1], ClientDataJson = [1], CreatedAt = _time.GetUtcNow() },
        });
        await db.SaveChangesAsync(Token);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string MembersPath(Guid tenantId) => $"/api/platform/tenants/{tenantId}/members";

    private static string OwnersPath(Guid tenantId) => $"/api/platform/tenants/{tenantId}/owners";

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(Token);

    private async Task<(Guid Id, string Host)> TenantAsync(string slug)
    {
        using var created = await _admin.PostAsJsonAsync(
            "/api/platform/tenants",
            new { slug, name = $"Tenant {slug}", market = "US", currency = "USD", timeZone = "America/New_York" },
            Token);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        return ((await BodyAsync(created)).GetProperty("id").GetGuid(), $"{slug}.demo.localhost");
    }

    private async Task<((Guid Id, string Host) Harbor, (Guid Id, string Host) Pier, string Email, Guid User)> MemberOfTwoAsync(
        string name, string role = SystemRoleKeys.Manager)
    {
        var harbor = await TenantAsync($"harbor-{name}");
        var pier = await TenantAsync($"pier-{name}");
        var email = SignInRows.NewEmail(name);
        var user = await SignInRows.AddAccountAsync(sql, email, _password);
        await AddMemberAsync(harbor.Id, user, role, name);
        await AddMemberAsync(pier.Id, user, role, name);
        return (harbor, pier, email, user);
    }

    private async Task SignInEverywhereAsync(string email, params (Guid Id, string Host)[] tenants)
    {
        foreach (var tenant in tenants)
        {
            await SignInRows.SignedInAsync(SignInRows.Browser(_api, tenant.Host), email, _password);
        }
    }

    private async Task<Guid> AddMemberAsync(Guid tenantId, Guid userId, string systemKey, string displayName, bool allStores = true)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var roleId = await db.Roles.Where(role => role.SystemKey == systemKey).Select(role => role.Id).SingleAsync(Token);
        var membership = new Membership { RoleId = roleId, DisplayName = displayName, UserId = userId, AllStores = allStores };
        db.Memberships.Add(membership);
        await db.SaveChangesAsync(Token);
        return membership.Id;
    }

    private static async Task<(string? Role, bool AllStores)> AccessAsync(HttpClient browser)
    {
        using var response = await browser.GetAsync("/api/backoffice/me", Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var me = await BodyAsync(response);
        return (me.GetProperty("role").GetProperty("name").GetString(), me.GetProperty("stores").GetProperty("allStores").GetBoolean());
    }

    private Task<HttpResponseMessage> InviteOwnerAsync(Guid tenantId, string email, string displayName) =>
        _admin.PostAsJsonAsync(OwnersPath(tenantId), new { email, displayName }, Token);

    private Task<HttpResponseMessage> TransferAsync(Guid tenantId, Guid from, Guid to) =>
        _admin.PostAsJsonAsync($"/api/platform/tenants/{tenantId}/ownership", new { fromMembershipId = from, toMembershipId = to }, Token);

    private async Task<List<JsonElement>> MembersAsync(Guid tenantId)
    {
        using var response = await _admin.GetAsync(MembersPath(tenantId), Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return [.. (await BodyAsync(response)).GetProperty("members").EnumerateArray()];
    }

    private async Task<int> CountAsync(string query, Guid id, DbLogin? login = null)
    {
        await using var connection = login is { } named ? await sql.OpenAsync(named) : await sql.OpenAsync();
        await using var command = new SqlCommand(query, connection);
        command.Parameters.AddWithValue("@id", id);
        return (int)(await command.ExecuteScalarAsync(Token))!;
    }

    private async Task<List<AuditLogEntry>> PlatformEntriesAsync(Guid userId)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        var key = userId.ToString("D");
        return await scope.ServiceProvider.GetRequiredService<DemoDbContext>().AuditLog.AsNoTracking()
            .Where(entry => entry.TenantId == null && entry.EntityType == "User" && entry.EntityKey == key)
            .OrderBy(entry => entry.Seq)
            .ToListAsync(Token);
    }

    private async Task<List<AuditLogEntry>> TenantEntriesAsync(Guid tenantId)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DemoDbContext>().AuditLog.AsNoTracking()
            .Where(entry => entry.TenantId == tenantId)
            .OrderBy(entry => entry.Seq)
            .ToListAsync(Token);
    }

    private async Task<IReadOnlyList<AuditChainBreak>> VerifyAllAsync()
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AuditChainVerifier>().VerifyAllAsync(Token);
    }
}
