using System.Net;
using System.Net.Http.Json;
using Demo.IntegrationTests.Sql;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.Auth;

/// <summary>"Your sessions": a member sees and ends only their own sessions in the host's tenant.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class SessionsApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    private readonly string _hostA = $"a-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _hostB = $"b-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private WebApplicationFactory<Program> _api = null!;
    private string _email = string.Empty;
    private string _colleague = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _api = sql.Api.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(_time)));
        var tenantA = await TenantRows.AddPlacedTenantAsync(sql, "sessions-a");
        var tenantB = await TenantRows.AddPlacedTenantAsync(sql, "sessions-b");
        await TenantRows.AddHostAsync(sql, tenantA, _hostA);
        await TenantRows.AddHostAsync(sql, tenantB, _hostB);

        _email = SignInRows.NewEmail("me");
        var me = await SignInRows.AddAccountAsync(sql, _email, _password);
        await SignInRows.AddMemberAsync(sql, tenantA, me);
        await SignInRows.AddMemberAsync(sql, tenantB, me);
        _colleague = SignInRows.NewEmail("colleague");
        await SignInRows.AddMemberAsync(sql, tenantA, await SignInRows.AddAccountAsync(sql, _colleague, _password));
    }

    public async ValueTask DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task The_list_shows_only_my_live_sessions_in_this_tenant_with_the_current_one_marked()
    {
        using var laptop = SignInRows.Browser(_api, _hostA);
        using var phone = SignInRows.Browser(_api, _hostA);
        using var ended = SignInRows.Browser(_api, _hostA);
        using var otherTenant = SignInRows.Browser(_api, _hostB);
        using var colleague = SignInRows.Browser(_api, _hostA);
        var laptopSession = await SignInRows.SignedInAsync(laptop, _email, _password);
        _time.Advance(TimeSpan.FromMinutes(1));
        var phoneSession = await SignInRows.SignedInAsync(phone, _email, _password);
        await SignInRows.SignedInAsync(ended, _email, _password);
        await ended.PostAsync("/api/auth/sign-out", null, TestContext.Current.CancellationToken);
        await SignInRows.SignedInAsync(otherTenant, _email, _password);
        await SignInRows.SignedInAsync(colleague, _colleague, _password);

        var sessions = await ListAsync(laptop);

        sessions.Select(session => (session.Id, session.IsCurrent, session.Device)).ShouldBe(
            [(phoneSession, false, "Chrome on Windows"), (laptopSession, true, "Chrome on Windows")]);
        var laptopRow = sessions.Single(session => session.Id == laptopSession);
        (laptopRow.ExpiresAt - laptopRow.SignedInAt).ShouldBe(TimeSpan.FromDays(7));
        laptopRow.LastActiveAt.ShouldBe(laptopRow.SignedInAt);
    }

    [Fact]
    public async Task A_session_unused_for_twelve_hours_is_no_longer_listed_or_revocable()
    {
        using var sharedComputer = SignInRows.Browser(_api, _hostA);
        var abandoned = await SignInRows.SignedInAsync(sharedComputer, _email, _password);
        _time.Advance(TimeSpan.FromHours(12) + TimeSpan.FromMinutes(6));
        using var laptop = SignInRows.Browser(_api, _hostA);
        var laptopSession = await SignInRows.SignedInAsync(laptop, _email, _password);

        var sessions = await ListAsync(laptop);
        using var revoke = await laptop.DeleteAsync($"/api/auth/sessions/{abandoned}", TestContext.Current.CancellationToken);

        sessions.Select(session => session.Id).ShouldBe([laptopSession]);
        revoke.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task I_cannot_revoke_a_colleagues_session_or_my_session_in_another_tenant()
    {
        using var me = SignInRows.Browser(_api, _hostA);
        using var colleague = SignInRows.Browser(_api, _hostA);
        using var meOnB = SignInRows.Browser(_api, _hostB);
        await SignInRows.SignedInAsync(me, _email, _password);
        var colleagueSession = await SignInRows.SignedInAsync(colleague, _colleague, _password);
        var mySessionOnB = await SignInRows.SignedInAsync(meOnB, _email, _password);

        using var revokeColleague = await me.DeleteAsync($"/api/auth/sessions/{colleagueSession}", TestContext.Current.CancellationToken);
        using var revokeOnB = await me.DeleteAsync($"/api/auth/sessions/{mySessionOnB}", TestContext.Current.CancellationToken);

        revokeColleague.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        revokeOnB.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await SignInRows.SessionRowsAsync(sql)).ShouldAllBe(row => row.RevokedAtUtc == null);
        (await SignInRows.ListSessionsAsync(colleague)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await SignInRows.ListSessionsAsync(meOnB)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Revoking_my_other_session_removes_it_from_the_list()
    {
        using var laptop = SignInRows.Browser(_api, _hostA);
        using var phone = SignInRows.Browser(_api, _hostA);
        var laptopSession = await SignInRows.SignedInAsync(laptop, _email, _password);
        var phoneSession = await SignInRows.SignedInAsync(phone, _email, _password);

        using var revoked = await laptop.DeleteAsync($"/api/auth/sessions/{phoneSession}", TestContext.Current.CancellationToken);
        using var again = await laptop.DeleteAsync($"/api/auth/sessions/{phoneSession}", TestContext.Current.CancellationToken);

        revoked.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        again.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ListAsync(laptop)).Select(session => session.Id).ShouldBe([laptopSession]);
    }

    [Fact]
    public async Task Revoking_the_current_session_signs_this_browser_out()
    {
        using var browser = SignInRows.Browser(_api, _hostA);
        var sessionId = await SignInRows.SignedInAsync(browser, _email, _password);

        using var revoked = await browser.DeleteAsync($"/api/auth/sessions/{sessionId}", TestContext.Current.CancellationToken);

        revoked.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await SignInRows.ListSessionsAsync(browser)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Sign_out_ends_the_session_and_answers_204_when_already_signed_out()
    {
        using var browser = SignInRows.Browser(_api, _hostA);
        var sessionId = await SignInRows.SignedInAsync(browser, _email, _password);

        using var first = await browser.PostAsync("/api/auth/sign-out", null, TestContext.Current.CancellationToken);
        using var second = await browser.PostAsync("/api/auth/sign-out", null, TestContext.Current.CancellationToken);

        first.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        second.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await SignInRows.SessionRowsAsync(sql)).Single(row => row.Id == sessionId).RevokedAtUtc.ShouldNotBeNull();
        (await SignInRows.ListSessionsAsync(browser)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Sign_out_everywhere_else_ends_my_other_sessions_here_at_once_and_in_other_tenants_within_five_minutes()
    {
        using var laptop = SignInRows.Browser(_api, _hostA);
        using var phone = SignInRows.Browser(_api, _hostA);
        using var otherTenant = SignInRows.Browser(_api, _hostB);
        using var colleague = SignInRows.Browser(_api, _hostA);
        var laptopSession = await SignInRows.SignedInAsync(laptop, _email, _password);
        await SignInRows.SignedInAsync(phone, _email, _password);
        await SignInRows.SignedInAsync(otherTenant, _email, _password);
        await SignInRows.SignedInAsync(colleague, _colleague, _password);

        using var response = await laptop.PostAsync("/api/auth/sessions/sign-out-others", null, TestContext.Current.CancellationToken);
        var phoneAtOnce = (await SignInRows.ListSessionsAsync(phone)).StatusCode;
        var otherTenantAtOnce = (await SignInRows.ListSessionsAsync(otherTenant)).StatusCode;
        _time.Advance(TimeSpan.FromMinutes(6));

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        phoneAtOnce.ShouldBe(HttpStatusCode.Unauthorized);
        otherTenantAtOnce.ShouldBe(HttpStatusCode.OK);
        (await SignInRows.ListSessionsAsync(otherTenant)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await SignInRows.ListSessionsAsync(colleague)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ListAsync(laptop)).Select(session => session.Id).ShouldBe([laptopSession]);
    }

    private static async Task<List<SessionBody>> ListAsync(HttpClient browser)
    {
        using var response = await SignInRows.ListSessionsAsync(browser);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<SessionListBody>(TestContext.Current.CancellationToken))!.Sessions;
    }
}
