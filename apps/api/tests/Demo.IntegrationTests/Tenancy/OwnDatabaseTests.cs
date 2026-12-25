using System.Net;
using System.Net.Http.Json;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.PlatformAuth;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Errors;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Demo.IntegrationTests.Tenancy;

/// <summary>The API with a restaurant in a database of its own: signing in, isolation, no storefront, and what platform staff can't do in it.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class OwnDatabaseTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly string _ownHost = $"own-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _sharedHost = $"shared-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _email = SignInRows.NewEmail("staff");
    private readonly string _password = SignInRows.NewPassword();
    private WebApplicationFactory<Program> _api = null!;
    private SqlServerFixture _performance = null!;
    private Guid _own;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _performance = await sql.PerformanceAsync();
        _api = PlacedTenants.Api(sql, _performance);
        _own = await PlacedTenants.AddAsync(sql, _performance, _ownHost, PlacementState.ReadOnly);
        await SignInRows.AddOwnerAsync(_performance, _own, await SignInRows.AddAccountAsync(_performance, _email, _password));
        await TenantRows.AddHostAsync(sql, await TenantRows.AddPlacedTenantAsync(sql, "shared"), _sharedHost);
    }

    public ValueTask DisposeAsync() => _api.DisposeAsync();

    [Fact]
    public async Task An_account_there_signs_in_there_and_nowhere_else()
    {
        using var own = SignInRows.Browser(_api, _ownHost);
        using var shared = SignInRows.Browser(_api, _sharedHost);

        using var signedIn = await SignInRows.SignInAsync(own, _email, _password);
        using var refused = await SignInRows.SignInAsync(shared, _email, _password);

        signedIn.StatusCode.ShouldBe(HttpStatusCode.OK);
        refused.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var me = await own.GetAsync("/api/backoffice/me", Token);
        me.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var elsewhere = new HttpRequestMessage(HttpMethod.Get, "/api/backoffice/me");
        elsewhere.Headers.Add("Cookie", SignInRows.SessionCookie(signedIn));
        using var other = _api.CreateDefaultClient(new Uri($"https://{_sharedHost}"));
        using var carried = await other.SendAsync(elsewhere, Token);
        carried.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_read_only_restaurant_has_no_storefront()
    {
        using var own = SignInRows.Browser(_api, _ownHost);
        using var shared = SignInRows.Browser(_api, _sharedHost);

        foreach (var path in new[] { "/api/storefront/main/probe", "/api/storefront" })
        {
            using var response = await own.GetAsync(path, Token);
            response.StatusCode.ShouldBe(HttpStatusCode.NotFound, path);
        }

        using var open = await shared.GetAsync("/api/storefront/main/probe", Token);
        open.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using var staff = await own.GetAsync("/api/backoffice/probe", Token);
        staff.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Platform_staff_cant_work_inside_it_and_are_told_why()
    {
        using var admin = await AdminAsync();

        using var store = await admin.PostAsJsonAsync($"/api/platform/tenants/{_own}/stores", new { slug = "new", name = "New", timeZone = "UTC", taxMarket = "us" }, Token);
        using var plan = await admin.PutAsJsonAsync($"/api/platform/tenants/{_own}/plan", new { plan = "starter", features = Array.Empty<string>() }, Token);
        using var support = await admin.PostAsJsonAsync("/api/platform/support-sessions", new { tenantId = _own, reason = "Ticket 7" }, Token);

        await ProblemResponse.ShouldBeAsync(store, HttpStatusCode.Conflict, ErrorCatalogue.OwnDatabase.Code);
        await ProblemResponse.ShouldBeAsync(plan, HttpStatusCode.Conflict, ErrorCatalogue.OwnDatabase.Code);
        await ProblemResponse.ShouldBeAsync(support, HttpStatusCode.Conflict, ErrorCatalogue.OwnDatabase.Code);
    }

    [Fact]
    public async Task Platform_staff_can_still_suspend_it()
    {
        using var admin = await AdminAsync();

        using var suspended = await admin.PostAsync($"/api/platform/tenants/{_own}/suspend", null, Token);

        suspended.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var own = SignInRows.Browser(_api, _ownHost);
        using var response = await own.GetAsync("/api/backoffice/probe", Token);
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private async Task<HttpClient> AdminAsync()
    {
        var email = SignInRows.NewEmail("admin");
        var (key, _) = await PlatformRows.AddMfaAsync(sql, await PlatformRows.AddStaffAsync(sql, email, _password));
        var admin = PlatformRows.Browser(_api);
        await PlatformRows.SignedInAsync(admin, email, _password, SignInRows.CodeFor(key, DateTimeOffset.UtcNow));
        return admin;
    }
}
