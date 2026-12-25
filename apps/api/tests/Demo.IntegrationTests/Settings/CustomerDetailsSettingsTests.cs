using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Customers;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.Reporting;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Access;
using Demo.Platform.Errors;
using Demo.Platform.Ordering;
using Demo.Platform.Taxes;
using Microsoft.EntityFrameworkCore;

namespace Demo.IntegrationTests.Settings;

/// <summary>How long a restaurant keeps its customers' details (D9.5 (5)).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class CustomerDetailsSettingsTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Path = "/api/backoffice/settings/customer-details";

    private readonly string _host = $"k-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private SalesPlace _place = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _place = await SalesRows.AddPlaceAsync(sql, "keeping", TaxPresets.Austin);
        await TenantRows.AddHostAsync(sql, _place.TenantId, _host);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task It_is_off_until_the_owner_sets_it_and_each_change_is_in_the_audit_log()
    {
        using var owner = await OwnerAsync();

        var first = await GetAsync(owner);
        using var on = await PutAsync(owner, 90, first.GetProperty("etag").GetString());
        var afterOn = await GetAsync(owner);
        using var off = await PutAsync(owner, null, on.Headers.ETag!.Tag);

        first.GetProperty("keepDays").ValueKind.ShouldBe(JsonValueKind.Null);
        first.GetProperty("canChange").GetBoolean().ShouldBeTrue();
        on.StatusCode.ShouldBe(HttpStatusCode.OK, await on.Content.ReadAsStringAsync(Ct));
        afterOn.GetProperty("keepDays").GetInt32().ShouldBe(90);
        afterOn.GetProperty("etag").GetString().ShouldBe(on.Headers.ETag.Tag);
        off.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await GetAsync(owner)).GetProperty("keepDays").ValueKind.ShouldBe(JsonValueKind.Null);
        var entries = await SalesRows.InTenantAsync(sql, _place.TenantId, db =>
            db.AuditLog.Where(row => row.EntityType == "TenantSettings").OrderBy(row => row.Seq).Select(row => row.Changes).ToListAsync(Ct));
        entries.Count.ShouldBe(2);
        entries.ShouldAllBe(changes => changes!.Contains("KeepOrderDetailsDays", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task A_change_needs_the_version_that_was_read()
    {
        using var owner = await OwnerAsync();
        var etag = (await GetAsync(owner)).GetProperty("etag").GetString();
        using var saved = await PutAsync(owner, 90, etag);

        using var without = await PutAsync(owner, 60, null);
        using var stale = await PutAsync(owner, 60, etag);

        saved.StatusCode.ShouldBe(HttpStatusCode.OK);
        await ProblemResponse.ShouldBeAsync(without, HttpStatusCode.PreconditionRequired, ErrorCatalogue.PreconditionRequired.Code);
        await ProblemResponse.ShouldBeAsync(stale, HttpStatusCode.PreconditionFailed, ErrorCatalogue.PreconditionFailed.Code);
        (await GetAsync(owner)).GetProperty("keepDays").GetInt32().ShouldBe(90);
    }

    [Fact]
    public async Task Another_setting_saved_meanwhile_is_a_change_too()
    {
        using var owner = await OwnerAsync();
        using var first = await PutAsync(owner, 90, (await GetAsync(owner)).GetProperty("etag").GetString());
        await SalesRows.InTenantAsync(sql, _place.TenantId, async db =>
        {
            (await db.TenantSettings.AsTracking().SingleAsync(Ct)).RequireStaffMfa = true;
            return await db.SaveChangesAsync(Ct);
        });

        using var stale = await PutAsync(owner, 60, first.Headers.ETag!.Tag);

        await ProblemResponse.ShouldBeAsync(stale, HttpStatusCode.PreconditionFailed, ErrorCatalogue.PreconditionFailed.Code);
    }

    [Theory]
    [InlineData(29)]
    [InlineData(3651)]
    public async Task Too_few_or_too_many_days_are_refused(int days)
    {
        using var owner = await OwnerAsync();

        using var saved = await PutAsync(owner, days, (await GetAsync(owner)).GetProperty("etag").GetString());
        using var preview = await owner.GetAsync($"{Path}/preview?keepDays={days}", Ct);

        await ProblemResponse.ShouldBeAsync(saved, HttpStatusCode.BadRequest, ErrorCatalogue.ValidationFailed.Code);
        await ProblemResponse.ShouldBeAsync(preview, HttpStatusCode.BadRequest, ErrorCatalogue.ValidationFailed.Code);
    }

    [Fact]
    public async Task The_preview_counts_what_would_go_and_says_when_the_next_one_does()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var customer = await CustomerRows.AddCustomerAsync(sql, _place, today);
        await CustomerRows.SellAsync(sql, _place, today.AddDays(-41), customer, 0, OrderStatus.Delivered);
        await CustomerRows.SellAsync(sql, _place, today.AddDays(-42), customer, 0, OrderStatus.OutForDelivery);
        var next = await CustomerRows.SellAsync(sql, _place, today.AddDays(-39), customer, 0, OrderStatus.Delivered);
        using var owner = await OwnerAsync();

        var forty = await owner.GetFromJsonAsync<JsonElement>($"{Path}/preview?keepDays=40", Ct);
        var ninety = await owner.GetFromJsonAsync<JsonElement>($"{Path}/preview?keepDays=90", Ct);

        var placed = await SalesRows.InTenantAsync(sql, _place.TenantId, db => db.Orders.Where(row => row.Id == next).Select(row => row.PlacedAtUtc).SingleAsync(Ct));
        forty.GetProperty("orders").GetInt32().ShouldBe(1);
        forty.GetProperty("nextAt").GetDateTimeOffset().UtcDateTime.ShouldBe(placed.AddDays(40));
        ninety.GetProperty("orders").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task Only_who_may_change_settings_in_every_store_can()
    {
        using var reader = await MemberAsync([Permissions.Settings.Read]);
        using var nobody = await MemberAsync([Permissions.Orders.Read]);
        using var oneStore = await MemberAsync([Permissions.Settings.Read, Permissions.Settings.Write], _place.Stores[0]);

        var seen = await GetAsync(reader);
        using var change = await PutAsync(reader, 90, seen.GetProperty("etag").GetString());
        using var look = await nobody.GetAsync(Path, Ct);
        using var inOneStore = await PutAsync(oneStore, 90, seen.GetProperty("etag").GetString());

        seen.GetProperty("canChange").GetBoolean().ShouldBeFalse();
        seen.GetProperty("readOnlyReason").GetString().ShouldNotBeNullOrWhiteSpace();
        await ProblemResponse.ShouldBeAsync(change, HttpStatusCode.Forbidden, ErrorCatalogue.PermissionDenied.Code);
        await ProblemResponse.ShouldBeAsync(look, HttpStatusCode.Forbidden, ErrorCatalogue.PermissionDenied.Code);
        await ProblemResponse.ShouldBeAsync(inOneStore, HttpStatusCode.Forbidden, ErrorCatalogue.AllStoresRequired.Code);
    }

    [Fact]
    public async Task A_shared_demo_restaurant_shows_it_read_only()
    {
        await TenantRows.MarkSeededAsync(sql, _place.TenantId);
        using var owner = await OwnerAsync();

        var seen = await GetAsync(owner);
        using var change = await PutAsync(owner, 90, seen.GetProperty("etag").GetString());

        seen.GetProperty("canChange").GetBoolean().ShouldBeFalse();
        await ProblemResponse.ShouldBeAsync(change, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked.Code);
    }

    private static Task<JsonElement> GetAsync(HttpClient browser) => browser.GetFromJsonAsync<JsonElement>(Path, Ct);

    private static async Task<HttpResponseMessage> PutAsync(HttpClient browser, int? keepDays, string? etag)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, Path) { Content = JsonContent.Create(new { keepDays }) };
        if (etag is not null)
        {
            request.Headers.Add("If-Match", etag);
        }

        return await browser.SendAsync(request, Ct);
    }

    private async Task<HttpClient> OwnerAsync()
    {
        var email = SignInRows.NewEmail("owner");
        await SignInRows.AddOwnerAsync(sql, _place.TenantId, await SignInRows.AddAccountAsync(sql, email, _password));
        return await SignedInAsync(email);
    }

    private async Task<HttpClient> MemberAsync(IEnumerable<string> permissions, Guid? onlyStore = null)
    {
        var email = SignInRows.NewEmail("member");
        var member = await SignInRows.AddMemberWithRoleAsync(sql, _place.TenantId, await SignInRows.AddAccountAsync(sql, email, _password), null, [.. permissions]);
        if (onlyStore is { } storeId)
        {
            await SalesRows.InTenantAsync(sql, _place.TenantId, async db =>
            {
                (await db.Memberships.AsTracking().SingleAsync(row => row.Id == member, Ct)).AllStores = false;
                db.MembershipStores.Add(new() { MembershipId = member, StoreId = storeId });
                return await db.SaveChangesAsync(Ct);
            });
        }

        return await SignedInAsync(email);
    }

    private async Task<HttpClient> SignedInAsync(string email)
    {
        var browser = SignInRows.Browser(sql.Api, _host);
        await SignInRows.SignedInAsync(browser, email, _password);
        return browser;
    }
}
