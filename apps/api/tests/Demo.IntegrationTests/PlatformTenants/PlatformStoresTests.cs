using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Api.PlatformTenants;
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
/// Stores at account level in the admin app (D1.2g): add, time zone and tax market with ETags (D5.2), deactivate and
/// reactivate, shared demo tenants protected, and every change on the tenant's audit chain.
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class PlatformStoresTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly string _password = SignInRows.NewPassword();
    private WebApplicationFactory<Program> _api = null!;
    private HttpClient _admin = null!;
    private Guid _tenant;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _api = sql.Api.WithWebHostBuilder(builder => builder.UseSetting("Demo:Enabled", "true"));
        var email = SignInRows.NewEmail("staff");
        var staff = await PlatformRows.AddStaffAsync(sql, email, _password);
        var (key, _) = await PlatformRows.AddMfaAsync(sql, staff);
        _admin = PlatformRows.Browser(_api);
        await PlatformRows.SignedInAsync(_admin, email, _password, SignInRows.CodeFor(key, DateTimeOffset.UtcNow));
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "harbor-stores");
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _api.DisposeAsync();
    }

    [Fact]
    public async Task An_added_store_is_listed_by_name_and_audited_on_the_tenants_chain()
    {
        using var second = await AddAsync("uptown", "Uptown", "America/Chicago");
        using var first = await AddAsync(" downtown ", " Downtown ");

        second.StatusCode.ShouldBe(HttpStatusCode.Created);
        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        var added = await BodyAsync(second);
        second.Headers.ETag!.ToString().ShouldBe(added.GetProperty("etag").GetString());
        var stores = await ListAsync(_tenant);
        stores.Select(store => store.GetProperty("name").GetString()).ShouldBe(["Downtown", "Uptown"]);
        stores.Select(store => store.GetProperty("slug").GetString()).ShouldBe(["downtown", "uptown"]);
        stores[1].GetProperty("timeZone").GetString().ShouldBe("America/Chicago");
        stores[1].GetProperty("taxMarket").GetString().ShouldBe("us");
        stores[1].GetProperty("status").GetString().ShouldBe("active");
        stores[1].GetProperty("etag").GetString().ShouldBe(added.GetProperty("etag").GetString());
        var entry = (await EntriesAsync(added)).Single(row => row.Action == "store.created");
        entry.ActorType.ShouldBe(ActorType.PlatformStaff);
        (await VerifyAllAsync()).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Up Town", "Uptown", "UTC", "US", "slug")]
    [InlineData("checkout", "Uptown", "UTC", "US", "slug")]
    [InlineData("uptown", "   ", "UTC", "US", "name")]
    [InlineData("uptown", "Uptown", "Mars/Olympus_Mons", "US", "timeZone")]
    [InlineData("uptown", "Uptown", "Australia/Sydney", "AU", "taxMarket")]
    public async Task A_store_outside_the_rules_is_refused_by_field(string slug, string name, string timeZone, string market, string field)
    {
        using var response = await AddAsync(slug, name, timeZone, market);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var errors = (await BodyAsync(response)).GetProperty("errors").EnumerateObject().Select(error => error.Name);
        errors.ShouldContain(error => string.Equals(error, field, StringComparison.OrdinalIgnoreCase));
        (await ListAsync(_tenant)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_slug_is_taken_once_per_tenant_even_when_its_store_is_archived()
    {
        var store = await BodyAsync(await AddAsync("uptown"));
        await ArchiveAsync(store.GetProperty("id").GetGuid());
        var other = await TenantRows.AddPlacedTenantAsync(sql, "pier-stores");

        using var again = await AddAsync("uptown");
        using var elsewhere = await AddAsync("uptown", tenant: other);

        await ProblemResponse.ShouldBeAsync(again, HttpStatusCode.Conflict, ErrorCatalogue.StoreSlugTaken.Code);
        elsewhere.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await ListAsync(_tenant)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Changing_time_zone_and_tax_market_needs_the_version_read()
    {
        var store = await BodyAsync(await AddAsync("uptown"));
        await TenantRows.SetMarketAsync(sql, _tenant, Market.AU, "AUD");
        var etag = store.GetProperty("etag").GetString()!;

        using var missing = await UpdateAsync(store, null);
        using var changed = await UpdateAsync(store, etag);
        using var stale = await UpdateAsync(store, etag, "Pacific/Auckland");
        using var invalid = await UpdateAsync(store, changed.Headers.ETag!.ToString(), "Nowhere");

        await ProblemResponse.ShouldBeAsync(missing, HttpStatusCode.PreconditionRequired, ErrorCatalogue.PreconditionRequired.Code);
        changed.StatusCode.ShouldBe(HttpStatusCode.OK);
        await ProblemResponse.ShouldBeAsync(stale, HttpStatusCode.PreconditionFailed, ErrorCatalogue.PreconditionFailed.Code);
        await ProblemResponse.ShouldBeAsync(invalid, HttpStatusCode.BadRequest, ErrorCatalogue.ValidationFailed.Code);
        var row = (await ListAsync(_tenant)).ShouldHaveSingleItem();
        row.GetProperty("timeZone").GetString().ShouldBe("Australia/Sydney");
        row.GetProperty("taxMarket").GetString().ShouldBe("au");
        var changes = (await EntriesAsync(store)).Single(entry => entry.Action == "store.updated").Changes.ShouldNotBeNull();
        foreach (var value in (string[])["America/New_York", "Australia/Sydney", "TaxMarket", "PreviousTimeZone"])
        {
            changes.ShouldContain(value);
        }
    }

    [Fact]
    public async Task A_stores_tax_market_has_to_fit_the_restaurants_currency()
    {
        var store = await BodyAsync(await AddAsync("uptown"));

        using var refused = await UpdateAsync(store, store.GetProperty("etag").GetString());

        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await BodyAsync(refused)).GetProperty("errors").EnumerateObject().Select(error => error.Name).ShouldBe(["TaxMarket"]);
        (await ListAsync(_tenant)).ShouldHaveSingleItem().GetProperty("taxMarket").GetString().ShouldBe("us");
    }

    [Fact]
    public async Task Deactivating_keeps_the_store_and_repeating_it_changes_nothing()
    {
        var store = await BodyAsync(await AddAsync("uptown"));

        using var deactivated = await PostAsync(store, "deactivate");
        using var repeated = await PostAsync(store, "deactivate");

        deactivated.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(deactivated)).GetProperty("status").GetString().ShouldBe("inactive");
        repeated.Headers.ETag.ShouldBe(deactivated.Headers.ETag);
        (await ListAsync(_tenant)).ShouldHaveSingleItem().GetProperty("status").GetString().ShouldBe("inactive");

        using var reactivated = await PostAsync(store, "reactivate");

        (await BodyAsync(reactivated)).GetProperty("status").GetString().ShouldBe("active");
        (await EntriesAsync(store)).Select(entry => entry.Action).Where(action => action.StartsWith("store.", StringComparison.Ordinal))
            .ShouldBe(["store.created", "store.deactivated", "store.updated", "store.reactivated", "store.updated"]);
        (await VerifyAllAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Deactivating_at_the_same_moment_succeeds_for_everyone_and_is_audited_once()
    {
        var store = await BodyAsync(await AddAsync("uptown"));

        var responses = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => PostAsync(store, "deactivate")));

        responses.ShouldAllBe(response => response.StatusCode == HttpStatusCode.OK);
        (await EntriesAsync(store)).Count(entry => entry.Action == "store.deactivated").ShouldBe(1);
    }

    [Fact]
    public async Task A_deleted_tenants_stores_are_gone()
    {
        var store = await BodyAsync(await AddAsync("uptown"));
        await TenantRows.SetStatusAsync(sql, _tenant, TenantStatus.Deleted);

        using var list = await _admin.GetAsync(StoresPath(_tenant), Token);
        using var add = await AddAsync("second");
        using var deactivate = await PostAsync(store, "deactivate");

        foreach (var response in (HttpResponseMessage[])[list, add, deactivate])
        {
            await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
        }
    }

    [Fact]
    public async Task A_shared_demo_restaurant_keeps_its_stores()
    {
        var store = await BodyAsync(await AddAsync("uptown"));
        await TenantRows.MarkSeededAsync(sql, _tenant);

        using var add = await AddAsync("second");
        using var update = await UpdateAsync(store, ifMatch: null);
        using var deactivate = await PostAsync(store, "deactivate");
        using var reactivate = await PostAsync(store, "reactivate");

        foreach (var response in (HttpResponseMessage[])[add, update, deactivate, reactivate])
        {
            await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked.Code);
        }
    }

    [Fact]
    public async Task Demo_admins_see_stores_and_change_nothing()
    {
        var store = await BodyAsync(await AddAsync("uptown"));
        using var demo = PlatformRows.Browser(_api);
        (await demo.PostAsync("/api/platform/auth/demo", null, Token)).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var list = await demo.GetAsync(StoresPath(_tenant), Token);
        using var add = await AddAsync("second", browser: demo);
        using var update = await UpdateAsync(store, store.GetProperty("etag").GetString(), browser: demo);
        using var deactivate = await PostAsync(store, "deactivate", browser: demo);
        using var reactivate = await PostAsync(store, "reactivate", browser: demo);

        list.StatusCode.ShouldBe(HttpStatusCode.OK);
        foreach (var response in (HttpResponseMessage[])[add, update, deactivate, reactivate])
        {
            await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked.Code);
        }
    }

    [Fact]
    public async Task A_store_is_reached_only_through_its_own_tenant()
    {
        var store = await BodyAsync(await AddAsync("uptown"));
        var other = await TenantRows.AddPlacedTenantAsync(sql, "pier-stores");
        await TenantRows.SetMarketAsync(sql, other, Market.AU, "AUD");

        using var update = await UpdateAsync(store, store.GetProperty("etag").GetString(), tenant: other);
        using var deactivate = await PostAsync(store, "deactivate", tenant: other);
        using var unknownTenant = await _admin.GetAsync(StoresPath(Guid.NewGuid()), Token);

        await ProblemResponse.ShouldBeAsync(update, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
        await ProblemResponse.ShouldBeAsync(deactivate, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
        await ProblemResponse.ShouldBeAsync(unknownTenant, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
        (await ListAsync(other)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Stores_need_platform_staff()
    {
        using var anonymous = PlatformRows.Browser(_api);

        using var list = await anonymous.GetAsync(StoresPath(_tenant), Token);

        list.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("austin", true)]
    [InlineData("store-2", true)]
    [InlineData("checkout", false)]
    [InlineData("accept-invite", false)]
    [InlineData("manage", false)]
    [InlineData("api", false)]
    [InlineData("no", false)]
    public void A_store_slug_is_never_a_page_of_the_site(string slug, bool allowed) =>
        (StoreRules.SlugProblems(slug).Count == 0).ShouldBe(allowed);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string StoresPath(Guid tenant) => $"/api/platform/tenants/{tenant}/stores";

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(Token);

    private Task<HttpResponseMessage> AddAsync(
        string slug, string name = "Uptown", string timeZone = "America/New_York", string market = "US", Guid? tenant = null, HttpClient? browser = null) =>
        (browser ?? _admin).PostAsJsonAsync(StoresPath(tenant ?? _tenant), new { slug, name, timeZone, taxMarket = market }, Token);

    private async Task<HttpResponseMessage> UpdateAsync(
        JsonElement store, string? ifMatch, string timeZone = "Australia/Sydney", Guid? tenant = null, HttpClient? browser = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"{StoresPath(tenant ?? _tenant)}/{store.GetProperty("id").GetGuid()}")
        {
            Content = JsonContent.Create(new { timeZone, taxMarket = "AU" }),
        };
        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        return await (browser ?? _admin).SendAsync(request, Token);
    }

    private Task<HttpResponseMessage> PostAsync(JsonElement store, string action, Guid? tenant = null, HttpClient? browser = null) =>
        (browser ?? _admin).PostAsync($"{StoresPath(tenant ?? _tenant)}/{store.GetProperty("id").GetGuid()}/{action}", null, Token);

    private async Task<List<JsonElement>> ListAsync(Guid tenant)
    {
        using var response = await _admin.GetAsync(StoresPath(tenant), Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return [.. (await BodyAsync(response)).GetProperty("stores").EnumerateArray()];
    }

    private async Task ArchiveAsync(Guid storeId)
    {
        await using var services = sql.CreateServices(TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        (await db.Stores.AsTracking().SingleAsync(store => store.Id == storeId, Token)).ArchivedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(Token);
    }

    private async Task<List<AuditLogEntry>> EntriesAsync(JsonElement store)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        var key = store.GetProperty("id").GetGuid().ToString("D");
        return await scope.ServiceProvider.GetRequiredService<DemoDbContext>().AuditLog.AsNoTracking()
            .Where(entry => entry.TenantId == _tenant && entry.EntityType == "Store" && entry.EntityKey == key)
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
