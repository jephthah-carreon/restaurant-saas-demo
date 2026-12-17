using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Demo.Data;
using Demo.Data.Audit;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Audit;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.PlatformAuth;

/// <summary>
/// Platform staff act on the platform chain (TenantId empty) as themselves (D1.2l): their sign-ins and sign-outs, demo
/// admins' included, are recorded there, and the nightly verifier checks that chain like any other (D5.3).
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class PlatformAuditTests(SqlServerFixture sql) : IAsyncLifetime
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    private readonly string _password = SignInRows.NewPassword();
    private WebApplicationFactory<Program> _api = null!;
    private string _email = string.Empty;
    private Guid _userId;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _api = sql.Api.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Demo:Enabled", "true");
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(_time));
        });
        _email = SignInRows.NewEmail("staff");
        _userId = await PlatformRows.AddStaffAsync(sql, _email, _password);
    }

    public async ValueTask DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task A_demo_admin_sign_in_and_sign_out_are_recorded_on_the_platform_chain_as_that_admin()
    {
        using var browser = PlatformRows.Browser(_api);

        using var signIn = await browser.PostAsync("/api/platform/auth/demo", null, TestContext.Current.CancellationToken);
        var session = await browser.GetFromJsonAsync<JsonElement>("/api/platform/auth/session", TestContext.Current.CancellationToken);
        using var signOut = await browser.PostAsync("/api/platform/auth/sign-out", null, TestContext.Current.CancellationToken);

        signIn.StatusCode.ShouldBe(HttpStatusCode.OK);
        signOut.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var name = session.GetProperty("displayName").GetString();
        var entries = await PlatformEntriesAsync();
        entries.Select(entry => entry.Action).ShouldBe(["platform.signed_in", "platform.signed_out"]);
        entries.ShouldAllBe(entry => entry.ActorType == ActorType.PlatformStaff && entry.ActorName == name
            && entry.UserId == null && entry.EntityType == "PlatformUser" && entry.EntityKey == entry.ActorId!.Value.ToString("D"));
        entries[0].ActorId.ShouldBe(entries[1].ActorId);
        JsonDocument.Parse(entries[0].Changes!).RootElement.GetProperty("method").GetString().ShouldBe("demo");
        entries.Select(entry => entry.Seq).ShouldBe([1L, 2L]);
        (await VerifyAllAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_sign_in_with_an_authenticator_code_is_recorded_once_with_its_method()
    {
        var (key, _) = await PlatformRows.AddMfaAsync(sql, _userId);
        using var browser = PlatformRows.Browser(_api);

        await PlatformRows.SignedInAsync(browser, _email, _password, SignInRows.CodeFor(key, _time.GetUtcNow()));

        var entry = (await PlatformEntriesAsync()).ShouldHaveSingleItem();
        entry.Action.ShouldBe("platform.signed_in");
        entry.ActorId.ShouldBe(_userId);
        entry.EntityKey.ShouldBe(_userId.ToString("D"));
        JsonDocument.Parse(entry.Changes!).RootElement.GetProperty("method").GetString().ShouldBe("authenticator");
    }

    [Fact]
    public async Task A_recovery_code_sign_in_says_so()
    {
        var (_, codes) = await PlatformRows.AddMfaAsync(sql, _userId);
        using var browser = PlatformRows.Browser(_api);

        using var first = await PlatformRows.SignInAsync(browser, _email, _password);
        using var second = await PlatformRows.SecondFactorAsync(browser, new { recoveryCode = codes[0] });

        second.StatusCode.ShouldBe(HttpStatusCode.OK);
        var entry = (await PlatformEntriesAsync()).ShouldHaveSingleItem();
        JsonDocument.Parse(entry.Changes!).RootElement.GetProperty("method").GetString().ShouldBe("recovery_code");
    }

    [Fact]
    public async Task A_password_sign_in_that_can_only_set_MFA_up_is_recorded_as_a_password_sign_in()
    {
        using var browser = PlatformRows.Browser(_api);

        using var signIn = await PlatformRows.SignInAsync(browser, _email, _password);

        signIn.StatusCode.ShouldBe(HttpStatusCode.OK);
        var entry = (await PlatformEntriesAsync()).ShouldHaveSingleItem();
        entry.ActorId.ShouldBe(_userId);
        JsonDocument.Parse(entry.Changes!).RootElement.GetProperty("method").GetString().ShouldBe("password");
    }

    [Fact]
    public async Task Failed_sign_ins_and_the_password_step_before_a_second_factor_write_nothing()
    {
        var (key, _) = await PlatformRows.AddMfaAsync(sql, _userId);
        using var browser = PlatformRows.Browser(_api);

        using var wrongPassword = await PlatformRows.SignInAsync(browser, _email, "not the password");
        using var password = await PlatformRows.SignInAsync(browser, _email, _password);
        using var wrongCode = await PlatformRows.SecondFactorAsync(browser, new { code = SignInRows.WrongCodeFor(key, _time.GetUtcNow()) });

        wrongPassword.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        password.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        wrongCode.StatusCode.ShouldNotBe(HttpStatusCode.OK);
        (await PlatformEntriesAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Signing_in_over_a_session_ends_that_session_on_the_record_then_names_the_new_person()
    {
        using var browser = PlatformRows.Browser(_api);
        using var first = await browser.PostAsync("/api/platform/auth/demo", null, TestContext.Current.CancellationToken);

        using var second = await PlatformRows.SignInAsync(browser, _email, _password);

        second.StatusCode.ShouldBe(HttpStatusCode.OK);
        var entries = await PlatformEntriesAsync();
        entries.Select(entry => entry.Action).ShouldBe(["platform.signed_in", "platform.signed_out", "platform.signed_in"]);
        entries[1].ActorId.ShouldBe(entries[0].ActorId);
        entries[1].EntityKey.ShouldBe(entries[0].EntityKey);
        entries[2].ActorId.ShouldBe(_userId);
        entries[2].EntityKey.ShouldBe(_userId.ToString("D"));
    }

    [Fact]
    public async Task The_password_step_of_a_two_factor_sign_in_over_a_session_records_that_session_ending()
    {
        await PlatformRows.AddMfaAsync(sql, _userId);
        using var browser = PlatformRows.Browser(_api);
        using var first = await browser.PostAsync("/api/platform/auth/demo", null, TestContext.Current.CancellationToken);

        using var password = await PlatformRows.SignInAsync(browser, _email, _password);

        password.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var entries = await PlatformEntriesAsync();
        entries.Select(entry => entry.Action).ShouldBe(["platform.signed_in", "platform.signed_out"]);
        entries[1].ActorId.ShouldBe(entries[0].ActorId);
    }

    [Fact]
    public async Task Without_a_session_the_admin_host_acts_anonymously_with_no_account()
    {
        using var browser = PlatformRows.Browser(_api);

        var actor = await ActorAsync(browser);

        actor.ActorType.ShouldBe(ActorType.Anonymous);
        actor.ActorId.ShouldBeNull();
        actor.UserId.ShouldBeNull();
    }

    [Fact]
    public async Task A_signed_in_staff_member_acts_under_their_name_as_it_is_now()
    {
        using var browser = PlatformRows.Browser(_api);
        using var signIn = await PlatformRows.SignInAsync(browser, _email, _password);

        var before = await ActorAsync(browser);
        await PlatformRows.RenameAsync(sql, _userId, "Renamed Staff");
        var after = await ActorAsync(browser);

        before.ActorType.ShouldBe(ActorType.PlatformStaff);
        before.ActorId.ShouldBe(_userId);
        before.UserId.ShouldBeNull();
        after.ActorName.ShouldBe("Renamed Staff");
    }

    [Fact]
    public async Task A_deleted_accounts_cookie_acts_anonymously()
    {
        using var browser = PlatformRows.Browser(_api);
        using var signIn = await PlatformRows.SignInAsync(browser, _email, _password);

        await PlatformRows.DeleteAsync(sql, _userId);
        var actor = await ActorAsync(browser);

        actor.ActorType.ShouldBe(ActorType.Anonymous);
    }

    [Fact]
    public async Task Signing_out_without_a_session_writes_nothing()
    {
        using var browser = PlatformRows.Browser(_api);

        using var signOut = await browser.PostAsync("/api/platform/auth/sign-out", null, TestContext.Current.CancellationToken);

        signOut.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await PlatformEntriesAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_demo_cleanup_removes_the_admin_but_keeps_their_entries()
    {
        using var browser = PlatformRows.Browser(_api);
        using var signIn = await browser.PostAsync("/api/platform/auth/demo", null, TestContext.Current.CancellationToken);
        _time.Advance(TimeSpan.FromHours(25));

        using var next = PlatformRows.Browser(_api);
        using var again = await next.PostAsync("/api/platform/auth/demo", null, TestContext.Current.CancellationToken);

        again.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await PlatformEntriesAsync()).Count.ShouldBe(2);
        (await VerifyAllAsync()).ShouldBeEmpty();
    }

    private static async Task<AuditActorProbe> ActorAsync(HttpClient browser) =>
        (await browser.GetFromJsonAsync<AuditActorProbe>("/api/platform/test/audit-actor", _json, TestContext.Current.CancellationToken))!;

    private async Task<List<AuditLogEntry>> PlatformEntriesAsync()
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DemoDbContext>().AuditLog.AsNoTracking()
            .Where(entry => entry.TenantId == null).OrderBy(entry => entry.Seq).ToListAsync(TestContext.Current.CancellationToken);
    }

    private async Task<IReadOnlyList<AuditChainBreak>> VerifyAllAsync()
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AuditChainVerifier>().VerifyAllAsync(TestContext.Current.CancellationToken);
    }
}
