using System.Net;
using System.Net.Http.Json;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.Sql;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.Auth;

/// <summary>
/// Each request checks the session row behind the cookie, and the account's security stamp every 5 minutes. Time-based
/// cases run on an API host of their own with a fake clock that starts now, so the browsers' cookie jars keep the cookies.
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class SessionCheckTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    private readonly string _hostA = $"a-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _hostB = $"b-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private WebApplicationFactory<Program> _api = null!;
    private Guid _tenantA;
    private Guid _tenantB;
    private string _email = string.Empty;
    private Guid _userId;
    private Guid _membershipId;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _api = sql.Api.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(_time)));
        _tenantA = await TenantRows.AddPlacedTenantAsync(sql, "check-a");
        _tenantB = await TenantRows.AddPlacedTenantAsync(sql, "check-b");
        await TenantRows.AddHostAsync(sql, _tenantA, _hostA);
        await TenantRows.AddHostAsync(sql, _tenantB, _hostB);
        _email = SignInRows.NewEmail("check");
        _userId = await SignInRows.AddAccountAsync(sql, _email, _password);
        _membershipId = await SignInRows.AddMemberAsync(sql, _tenantA, _userId);
    }

    public async ValueTask DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task A_signed_out_request_to_a_session_endpoint_gets_a_401_problem_not_a_redirect()
    {
        using var browser = SignInRows.Browser(_api, _hostA);

        using var response = await SignInRows.ListSessionsAsync(browser);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Headers.Location.ShouldBeNull();
        (await response.ReadProblemAsync()).GetProperty("status").GetInt32().ShouldBe(401);
    }

    [Fact]
    public async Task A_revoked_session_is_signed_out_on_its_next_request()
    {
        using var phone = SignInRows.Browser(_api, _hostA);
        using var laptop = SignInRows.Browser(_api, _hostA);
        var phoneSession = await SignInRows.SignedInAsync(phone, _email, _password);
        await SignInRows.SignedInAsync(laptop, _email, _password);

        using var revoked = await laptop.DeleteAsync($"/api/auth/sessions/{phoneSession}", TestContext.Current.CancellationToken);
        using var after = await SignInRows.ListSessionsAsync(phone);

        revoked.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        after.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        after.Headers.GetValues("Set-Cookie").ShouldContain(cookie => cookie.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task An_archived_membership_signs_its_sessions_out()
    {
        using var browser = SignInRows.Browser(_api, _hostA);
        await SignInRows.SignedInAsync(browser, _email, _password);

        await SignInRows.ArchiveMemberAsync(sql, _tenantA, _membershipId);

        (await SignInRows.ListSessionsAsync(browser)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_session_cookie_on_routes_without_a_tenant_is_ignored()
    {
        using var browser = SignInRows.Browser(_api, _hostA);
        await SignInRows.SignedInAsync(browser, _email, _password);

        (await browser.GetAsync("/health/live", TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await browser.GetAsync("/api/openapi/backoffice.json", TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await browser.GetFromJsonAsync<bool>("/test/signed-in", TestContext.Current.CancellationToken)).ShouldBeFalse();
        (await SignInRows.ListSessionsAsync(browser)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Another_tenants_session_cookie_gets_404_on_this_host()
    {
        using var client = _api.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri($"https://{_hostA}"),
            HandleCookies = false,
        });
        using var signIn = await SignInRows.SignInAsync(client, _email, _password);
        var cookie = signIn.Headers.GetValues("Set-Cookie").Single().Split(';')[0];

        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://{_hostB}/api/auth/sessions");
        request.Headers.Add("Cookie", cookie);
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_changed_security_stamp_signs_the_session_out_within_five_minutes()
    {
        using var browser = SignInRows.Browser(_api, _hostA);
        var sessionId = await SignInRows.SignedInAsync(browser, _email, _password);

        await SignInRows.UpdateSecurityStampAsync(sql, _userId);
        _time.Advance(TimeSpan.FromMinutes(4));
        var beforeCheck = (await SignInRows.ListSessionsAsync(browser)).StatusCode;
        _time.Advance(TimeSpan.FromMinutes(2));
        var afterCheck = (await SignInRows.ListSessionsAsync(browser)).StatusCode;

        beforeCheck.ShouldBe(HttpStatusCode.OK);
        afterCheck.ShouldBe(HttpStatusCode.Unauthorized);
        (await SignInRows.SessionRowsAsync(sql)).Single(row => row.Id == sessionId).RevokedAtUtc.ShouldNotBeNull();
    }

    [Fact]
    public async Task An_unchanged_stamp_keeps_the_session_and_its_tenant_and_session_claims()
    {
        using var browser = SignInRows.Browser(_api, _hostA);
        var sessionId = await SignInRows.SignedInAsync(browser, _email, _password);

        _time.Advance(TimeSpan.FromMinutes(6));
        (await SignInRows.ListSessionsAsync(browser)).StatusCode.ShouldBe(HttpStatusCode.OK);
        _time.Advance(TimeSpan.FromMinutes(6));
        var sessions = await ListAsync(browser);

        sessions.Sessions.ShouldHaveSingleItem().ShouldSatisfyAllConditions(
            session => session.Id.ShouldBe(sessionId),
            session => session.IsCurrent.ShouldBeTrue());
    }

    [Fact]
    public async Task Twelve_hours_without_a_request_signs_the_session_out()
    {
        using var browser = SignInRows.Browser(_api, _hostA);
        await SignInRows.SignedInAsync(browser, _email, _password);

        _time.Advance(TimeSpan.FromHours(12) + TimeSpan.FromMinutes(1));

        (await SignInRows.ListSessionsAsync(browser)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Use_keeps_the_session_past_twelve_hours_but_not_past_seven_days()
    {
        using var browser = SignInRows.Browser(_api, _hostA);
        await SignInRows.SignedInAsync(browser, _email, _password);
        var answers = new List<(double Hours, HttpStatusCode Status)>();

        for (var hours = 7; hours <= 7 * 24 + 7; hours += 7)
        {
            _time.Advance(TimeSpan.FromHours(7));
            answers.Add((hours, (await SignInRows.ListSessionsAsync(browser)).StatusCode));
        }

        answers.Where(answer => answer.Hours < 7 * 24).ShouldAllBe(answer => answer.Status == HttpStatusCode.OK);
        answers.Where(answer => answer.Hours >= 7 * 24).ShouldAllBe(answer => answer.Status == HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Last_seen_is_written_at_most_every_five_minutes()
    {
        using var browser = SignInRows.Browser(_api, _hostA);
        var sessionId = await SignInRows.SignedInAsync(browser, _email, _password);
        var signedInAt = (await SignInRows.SessionRowsAsync(sql)).Single().LastSeenAtUtc;

        _time.Advance(TimeSpan.FromMinutes(2));
        await SignInRows.ListSessionsAsync(browser);
        var afterTwo = (await SignInRows.SessionRowsAsync(sql)).Single(row => row.Id == sessionId).LastSeenAtUtc;
        _time.Advance(TimeSpan.FromMinutes(4));
        await SignInRows.ListSessionsAsync(browser);
        var afterSix = (await SignInRows.SessionRowsAsync(sql)).Single(row => row.Id == sessionId).LastSeenAtUtc;

        afterTwo.ShouldBe(signedInAt);
        afterSix.ShouldBe(signedInAt + TimeSpan.FromMinutes(6), TimeSpan.FromMilliseconds(1));
    }

    private static async Task<SessionListBody> ListAsync(HttpClient browser)
    {
        using var response = await SignInRows.ListSessionsAsync(browser);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<SessionListBody>(TestContext.Current.CancellationToken))!;
    }
}
