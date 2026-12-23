using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Data;
using Demo.Data.Audit;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.PlatformAuth;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Audit;
using Demo.Platform.Errors;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.PlatformTenants;

/// <summary>
/// Plans, limits and feature switches (D1.2g): staff change a tenant's plan and features with its ETag, a write past a
/// limit is refused with <c>plan.limit_reached</c>, and the back office reads the features from <c>/me</c>.
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class PlatformPlansTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly string _password = SignInRows.NewPassword();
    private WebApplicationFactory<Program> _api = null!;
    private HttpClient _admin = null!;
    private Guid _tenant;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _api = sql.Api.WithWebHostBuilder(builder => builder.UseSetting("Demo:Enabled", "true"));
        var email = SignInRows.NewEmail("staff");
        var staff = await PlatformRows.AddStaffAsync(sql, email, _password);
        var (key, _) = await PlatformRows.AddMfaAsync(sql, staff);
        _admin = PlatformRows.Browser(_api);
        await PlatformRows.SignedInAsync(_admin, email, _password, SignInRows.CodeFor(key, DateTimeOffset.UtcNow));
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "harbor-plans");
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _api.DisposeAsync();
    }

    [Fact]
    public async Task The_plans_come_smallest_first_with_their_limits()
    {
        using var response = await _admin.GetAsync("/api/platform/plans", Token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(response)).GetProperty("plans").EnumerateArray()
            .Select(plan => (
                plan.GetProperty("key").GetString(),
                plan.GetProperty("maxStores").GetInt32(),
                plan.GetProperty("maxStaff").GetInt32(),
                plan.GetProperty("maxDevices").GetInt32()))
            .ShouldBe([("starter", 1, 10, 2), ("standard", 5, 25, 10), ("business", 25, 250, 100)]);
    }

    [Fact]
    public async Task A_new_tenant_is_on_standard_with_every_feature_and_its_own_use()
    {
        var other = await TenantRows.AddPlacedTenantAsync(sql, "pier-plans");
        (await AddStoreAsync("pier", other)).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await AddStoreAsync("uptown")).StatusCode.ShouldBe(HttpStatusCode.Created);
        var closed = await BodyAsync(await AddStoreAsync("downtown"));
        (await StoreActionAsync(closed, "deactivate")).StatusCode.ShouldBe(HttpStatusCode.OK);
        await AddMembersAsync(2);

        var plan = await PlanAsync();

        plan.GetProperty("plan").GetProperty("key").GetString().ShouldBe("standard");
        plan.GetProperty("stores").GetInt32().ShouldBe(1);
        plan.GetProperty("staff").GetInt32().ShouldBe(2);
        On(plan).ShouldBe(["devices", "promo-codes", "delivery"]);
    }

    [Fact]
    public async Task Changing_the_plan_and_features_needs_the_version_read_and_is_audited_once()
    {
        var before = await PlanAsync();
        var etag = before.GetProperty("etag").GetString();

        using var missing = await UpdateAsync(null, "starter", []);
        await ShouldBeAsync(missing, ErrorCatalogue.PreconditionRequired);
        using var changed = await UpdateAsync(etag, "business", ["delivery", "devices"]);
        changed.StatusCode.ShouldBe(HttpStatusCode.OK);
        var after = await BodyAsync(changed);
        using var stale = await UpdateAsync(etag, "starter", []);
        await ShouldBeAsync(stale, ErrorCatalogue.PreconditionFailed);
        using var same = await UpdateAsync(after.GetProperty("etag").GetString(), "business", ["devices", "delivery"]);

        after.GetProperty("etag").GetString().ShouldNotBe(etag);
        changed.Headers.ETag!.ToString().ShouldBe(after.GetProperty("etag").GetString());
        after.GetProperty("plan").GetProperty("key").GetString().ShouldBe("business");
        On(after).ShouldBe(["devices", "delivery"]);
        (await BodyAsync(same)).GetProperty("etag").GetString().ShouldBe(after.GetProperty("etag").GetString());
        On(await PlanAsync()).ShouldBe(["devices", "delivery"]);
        var entry = (await PlanEntriesAsync()).ShouldHaveSingleItem();
        entry.ActorType.ShouldBe(ActorType.PlatformStaff);
        (await VerifyAllAsync()).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("platinum", "devices", "plan")]
    [InlineData("STANDARD", "devices", "plan")]
    [InlineData("starter", "teleport", "features")]
    public async Task An_unknown_plan_or_feature_is_refused_by_field(string plan, string feature, string field)
    {
        using var response = await UpdateAsync((await PlanAsync()).GetProperty("etag").GetString(), plan, [feature]);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await BodyAsync(response)).GetProperty("errors").EnumerateObject()
            .ShouldContain(error => string.Equals(error.Name, field, StringComparison.OrdinalIgnoreCase));
        (await PlanAsync()).GetProperty("plan").GetProperty("key").GetString().ShouldBe("standard");
    }

    [Fact]
    public async Task Stores_past_the_plan_are_refused_until_one_is_deactivated()
    {
        await MoveToAsync("starter");
        var first = await BodyAsync(await AddStoreAsync("uptown"));

        using var second = await AddStoreAsync("downtown");
        await ShouldBeAsync(second, ErrorCatalogue.PlanLimitReached);
        (await StoreActionAsync(first, "reactivate")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await StoreActionAsync(first, "deactivate")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await AddStoreAsync("downtown")).StatusCode.ShouldBe(HttpStatusCode.Created);
        using var back = await StoreActionAsync(first, "reactivate");
        await ShouldBeAsync(back, ErrorCatalogue.PlanLimitReached);

        (await PlanAsync()).GetProperty("stores").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task The_last_place_goes_to_one_of_the_stores_added_at_the_same_moment()
    {
        await MoveToAsync("starter");

        var responses = await Task.WhenAll(Enumerable.Range(1, 6).Select(number => AddStoreAsync($"store-{number}")));

        responses.Count(response => response.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        responses.Count(response => response.StatusCode == HttpStatusCode.Conflict).ShouldBe(5);
        (await PlanAsync()).GetProperty("stores").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task Reactivating_a_store_into_the_last_place_at_the_same_moment_succeeds_for_everyone()
    {
        await MoveToAsync("starter");
        var store = await BodyAsync(await AddStoreAsync("uptown"));
        (await StoreActionAsync(store, "deactivate")).StatusCode.ShouldBe(HttpStatusCode.OK);

        var responses = await Task.WhenAll(Enumerable.Range(1, 6).Select(_ => StoreActionAsync(store, "reactivate")));

        responses.ShouldAllBe(response => response.StatusCode == HttpStatusCode.OK);
    }

    [Fact]
    public async Task Invites_at_the_same_moment_fill_the_last_places_and_never_fail()
    {
        var host = $"plans-{Guid.NewGuid():N}.demo.localhost";
        await TenantRows.AddHostAsync(sql, _tenant, host);
        await MoveToAsync("starter");
        var ownerEmail = SignInRows.NewEmail("owner");
        await SignInRows.AddOwnerAsync(sql, _tenant, await SignInRows.AddAccountAsync(sql, ownerEmail, _password));
        var role = await InviteRows.AddRoleAsync(sql, _tenant, Demo.Platform.Access.Permissions.Orders.Read);
        await AddMembersAsync(4);
        using var owner = SignInRows.Browser(_api, host);
        await SignInRows.SignedInAsync(owner, ownerEmail, _password);
        var expired = Enumerable.Range(1, 4).Select(number => SignInRows.NewEmail($"again-{number}")).ToList();
        foreach (var email in expired)
        {
            (await InviteAsync(owner, email, role)).StatusCode.ShouldBe(HttpStatusCode.Created);
        }

        await ExpireInvitesAsync();
        var emails = expired.Concat(Enumerable.Range(1, 4).Select(number => SignInRows.NewEmail($"new-{number}")));
        var responses = await Task.WhenAll(emails.Select(email => InviteAsync(owner, email, role)));

        responses.Count(response => response.StatusCode == HttpStatusCode.Created).ShouldBe(4);
        responses.Count(response => response.StatusCode == HttpStatusCode.Conflict).ShouldBe(4);
        (await PlanAsync()).GetProperty("staff").GetInt32().ShouldBe(10);
    }

    [Fact]
    public async Task A_plan_smaller_than_the_use_removes_nothing_and_refuses_more()
    {
        (await AddStoreAsync("uptown")).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await AddStoreAsync("downtown")).StatusCode.ShouldBe(HttpStatusCode.Created);

        await MoveToAsync("starter");

        (await PlanAsync()).GetProperty("stores").GetInt32().ShouldBe(2);
        using var more = await AddStoreAsync("midtown");
        await ShouldBeAsync(more, ErrorCatalogue.PlanLimitReached);
    }

    [Fact]
    public async Task People_past_the_plan_cant_be_invited_by_staff_or_by_the_restaurant()
    {
        var host = $"plans-{Guid.NewGuid():N}.demo.localhost";
        await TenantRows.AddHostAsync(sql, _tenant, host);
        await MoveToAsync("starter");
        var ownerEmail = SignInRows.NewEmail("owner");
        await SignInRows.AddOwnerAsync(sql, _tenant, await SignInRows.AddAccountAsync(sql, ownerEmail, _password));
        var role = await InviteRows.AddRoleAsync(sql, _tenant, Demo.Platform.Access.Permissions.Orders.Read);
        await AddMembersAsync(7);
        using var owner = SignInRows.Browser(_api, host);
        await SignInRows.SignedInAsync(owner, ownerEmail, _password);

        using var last = await InviteAsync(owner, SignInRows.NewEmail("last"), role);
        last.StatusCode.ShouldBe(HttpStatusCode.Created, await last.Content.ReadAsStringAsync(Token));
        using var refused = await InviteAsync(owner, SignInRows.NewEmail("late"), role);
        await ShouldBeAsync(refused, ErrorCatalogue.PlanLimitReached);
        using var byStaff = await _admin.PostAsJsonAsync(
            $"/api/platform/tenants/{_tenant}/owners", new { email = SignInRows.NewEmail("second"), displayName = "Second owner" }, Token);
        await ShouldBeAsync(byStaff, ErrorCatalogue.PlanLimitReached);

        (await PlanAsync()).GetProperty("staff").GetInt32().ShouldBe(10);
        await ExpireInvitesAsync();
        (await PlanAsync()).GetProperty("staff").GetInt32().ShouldBe(9);
        (await InviteAsync(owner, SignInRows.NewEmail("late"), role)).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task The_back_office_reads_the_features_left_on()
    {
        var host = $"plans-{Guid.NewGuid():N}.demo.localhost";
        await TenantRows.AddHostAsync(sql, _tenant, host);
        var ownerEmail = SignInRows.NewEmail("owner");
        await SignInRows.AddOwnerAsync(sql, _tenant, await SignInRows.AddAccountAsync(sql, ownerEmail, _password));
        using var owner = SignInRows.Browser(_api, host);
        await SignInRows.SignedInAsync(owner, ownerEmail, _password);

        (await MyFeaturesAsync(owner)).ShouldBe(["devices", "promo-codes", "delivery"]);
        (await UpdateAsync((await PlanAsync()).GetProperty("etag").GetString(), "standard", ["delivery"])).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await MyFeaturesAsync(owner)).ShouldBe(["delivery"]);
    }

    [Fact]
    public async Task A_shared_demo_restaurant_and_a_deleted_tenant_keep_their_plans()
    {
        await TenantRows.MarkSeededAsync(sql, _tenant);
        using var seeded = await UpdateAsync(null, "business", []);
        await ShouldBeAsync(seeded, ErrorCatalogue.DemoActionBlocked);

        await TenantRows.SetStatusAsync(sql, _tenant, TenantStatus.Deleted);
        using var read = await _admin.GetAsync(PlanPath(_tenant), Token);
        await ShouldBeAsync(read, ErrorCatalogue.NotFound);
        using var changed = await UpdateAsync(null, "business", []);
        await ShouldBeAsync(changed, ErrorCatalogue.NotFound);
    }

    [Fact]
    public async Task Plans_need_platform_staff()
    {
        using var visitor = PlatformRows.Browser(_api);

        using var plans = await visitor.GetAsync("/api/platform/plans", Token);
        using var plan = await visitor.GetAsync(PlanPath(_tenant), Token);
        using var change = await UpdateAsync("\"AAAAAAAAB9E=\"", "business", [], visitor);

        plans.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        plan.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        change.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Demo_admins_see_plans_and_change_nothing()
    {
        using var demo = PlatformRows.Browser(_api);
        (await demo.PostAsync("/api/platform/auth/demo", null, Token)).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var plan = await demo.GetAsync(PlanPath(_tenant), Token);
        using var change = await UpdateAsync((await PlanAsync()).GetProperty("etag").GetString(), "business", [], demo);

        plan.StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldBeAsync(change, ErrorCatalogue.DemoActionBlocked);
    }

    private static Task ShouldBeAsync(HttpResponseMessage response, ErrorDefinition error) =>
        ProblemResponse.ShouldBeAsync(response, (HttpStatusCode)error.Status, error.Code);

    private static string PlanPath(Guid tenant) => $"/api/platform/tenants/{tenant}/plan";

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(Token);

    private static List<string?> On(JsonElement plan) =>
        [.. plan.GetProperty("features").EnumerateArray()
            .Where(feature => feature.GetProperty("enabled").GetBoolean())
            .Select(feature => feature.GetProperty("key").GetString())];

    private static async Task<List<string?>> MyFeaturesAsync(HttpClient browser)
    {
        using var response = await browser.GetAsync("/api/backoffice/me", Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return [.. (await BodyAsync(response)).GetProperty("features").EnumerateArray().Select(feature => feature.GetString())];
    }

    private static Task<HttpResponseMessage> InviteAsync(HttpClient browser, string email, Guid roleId) => browser.PostAsJsonAsync(
        "/api/backoffice/staff/invites",
        new { email, displayName = "New starter", roleId, allStores = true },
        Token);

    private async Task<JsonElement> PlanAsync()
    {
        using var response = await _admin.GetAsync(PlanPath(_tenant), Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var plan = await BodyAsync(response);
        response.Headers.ETag!.ToString().ShouldBe(plan.GetProperty("etag").GetString());
        return plan;
    }

    private async Task<HttpResponseMessage> UpdateAsync(string? ifMatch, string plan, string[] features, HttpClient? browser = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, PlanPath(_tenant)) { Content = JsonContent.Create(new { plan, features }) };
        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        return await (browser ?? _admin).SendAsync(request, Token);
    }

    private async Task MoveToAsync(string plan)
    {
        using var response = await UpdateAsync((await PlanAsync()).GetProperty("etag").GetString(), plan, ["devices", "promo-codes", "delivery"]);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private Task<HttpResponseMessage> AddStoreAsync(string slug, Guid? tenant = null) => _admin.PostAsJsonAsync(
        $"/api/platform/tenants/{tenant ?? _tenant}/stores",
        new { slug, name = slug, timeZone = "America/New_York", taxMarket = "US" },
        Token);

    private Task<HttpResponseMessage> StoreActionAsync(JsonElement store, string action) =>
        _admin.PostAsync($"/api/platform/tenants/{_tenant}/stores/{store.GetProperty("id").GetGuid()}/{action}", null, Token);

    private async Task AddMembersAsync(int count)
    {
        for (var added = 0; added < count; added++)
        {
            await SignInRows.AddMemberAsync(sql, _tenant, await SignInRows.AddAccountAsync(sql, SignInRows.NewEmail("member"), null));
        }
    }

    private async Task ExpireInvitesAsync()
    {
        await using var services = sql.CreateServices(TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);
        await scope.ServiceProvider.GetRequiredService<DemoDbContext>().Invites
            .ExecuteUpdateAsync(update => update.SetProperty(invite => invite.ExpiresAtUtc, DateTime.UtcNow.AddMinutes(-1)), Token);
    }

    private async Task<List<AuditLogEntry>> PlanEntriesAsync()
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DemoDbContext>().AuditLog.AsNoTracking()
            .Where(entry => entry.Action == "tenant.plan_updated")
            .ToListAsync(Token);
    }

    private async Task<IReadOnlyList<AuditChainBreak>> VerifyAllAsync()
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AuditChainVerifier>().VerifyAllAsync(Token);
    }
}
