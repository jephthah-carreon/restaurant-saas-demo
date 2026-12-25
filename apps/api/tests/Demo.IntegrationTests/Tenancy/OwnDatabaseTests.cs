using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.PlatformAuth;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Errors;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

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
    public async Task Only_there_does_a_role_let_someone_run_the_comparison()
    {
        var shared = await TenantRows.AddPlacedTenantAsync(sql, "plain");
        var sharedHost = $"plain-{Guid.NewGuid():N}.demo.localhost";
        await TenantRows.AddHostAsync(sql, shared, sharedHost);
        var email = SignInRows.NewEmail("analyst");
        await SignInRows.AddMemberWithRoleAsync(sql, shared, await SignInRows.AddAccountAsync(sql, email, _password), null, ["reports.read", "performance.run"]);
        using var own = SignInRows.Browser(_api, _ownHost);
        using var other = SignInRows.Browser(_api, sharedHost);
        await SignInRows.SignedInAsync(own, _email, _password);
        await SignInRows.SignedInAsync(other, email, _password);

        (await PermissionsAsync(own)).ShouldContain("performance.run");
        (await PermissionsAsync(other)).ShouldBe(["reports.read"]);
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
        using var hub = await own.PostAsync("/hubs/storefront/negotiate?negotiateVersion=1", null, Token);
        hub.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var openHub = await shared.PostAsync("/hubs/storefront/negotiate?negotiateVersion=1", null, Token);
        openHub.StatusCode.ShouldNotBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Nobody_changes_a_read_only_restaurant_but_its_owner_can_look_and_search()
    {
        using var own = SignInRows.Browser(_api, _ownHost);
        await SignInRows.SignedInAsync(own, _email, _password);

        using var category = await own.PostAsJsonAsync("/api/backoffice/menu/categories", new { name = "Soups" }, Token);
        using var menu = await own.GetAsync("/api/backoffice/menu", Token);
        using var search = await own.PostAsJsonAsync("/api/backoffice/customers/search", new { search = "" }, Token);

        await ProblemResponse.ShouldBeAsync(category, HttpStatusCode.Conflict, ErrorCatalogue.RestaurantReadOnly.Code);
        menu.StatusCode.ShouldBe(HttpStatusCode.OK);
        search.StatusCode.ShouldBe(HttpStatusCode.OK);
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

    [Theory]
    [InlineData("stores")]
    [InlineData("devices")]
    [InlineData("members")]
    [InlineData("plan")]
    public async Task Platform_staff_are_told_instead_of_shown_an_empty_list(string part)
    {
        using var admin = await AdminAsync();

        using var response = await admin.GetAsync($"/api/platform/tenants/{_own}/{part}", Token);

        await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.Conflict, ErrorCatalogue.OwnDatabase.Code);
    }

    [Fact]
    public async Task Its_stores_arent_counted_as_none()
    {
        using var admin = await AdminAsync();

        var detail = await admin.GetFromJsonAsync<JsonElement>($"/api/platform/tenants/{_own}", Token);
        var list = await admin.GetFromJsonAsync<JsonElement>("/api/platform/tenants", Token);

        detail.GetProperty("storeCount").ValueKind.ShouldBe(JsonValueKind.Null);
        list.GetProperty("tenants").EnumerateArray().Single(tenant => tenant.GetProperty("id").GetGuid() == _own)
            .GetProperty("storeCount").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public void Every_admin_route_about_a_tenant_names_it_in_a_way_the_refusal_sees()
    {
        var parameters = _api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Select(endpoint => endpoint.RoutePattern)
            .Where(pattern => pattern.RawText!.TrimStart('/').StartsWith("api/platform/tenants/{", StringComparison.Ordinal))
            .Select(pattern => pattern.Parameters[0].Name)
            .ToList();

        parameters.Count.ShouldBeGreaterThan(10);
        parameters.Distinct().ShouldBeSubsetOf(["id", "tenantId"]);
    }

    [Fact]
    public async Task Platform_staff_can_still_suspend_it_which_ends_its_sessions_for_good()
    {
        using var admin = await AdminAsync();
        using var own = SignInRows.Browser(_api, _ownHost);
        await SignInRows.SignedInAsync(own, _email, _password);

        using var suspended = await admin.PostAsync($"/api/platform/tenants/{_own}/suspend", null, Token);

        suspended.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var response = await own.GetAsync("/api/backoffice/probe", Token);
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var reactivated = await admin.PostAsync($"/api/platform/tenants/{_own}/reactivate", null, Token);
        reactivated.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var afterwards = await SignInRows.ListSessionsAsync(own);
        afterwards.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private static async Task<List<string?>> PermissionsAsync(HttpClient browser)
    {
        var me = await browser.GetFromJsonAsync<JsonElement>("/api/backoffice/me", Token);
        return [.. me.GetProperty("permissions").EnumerateArray().Select(permission => permission.GetString())];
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
