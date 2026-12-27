using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Demo.Data;
using Demo.Data.Audit;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.PlatformAuth;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Access;
using Demo.Platform.Audit;
using Demo.Platform.Devices;
using Demo.Platform.Errors;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Devices;

/// <summary>
/// POS terminals and kiosks (D1.12d): the back office lists, adds, renames, disables and pairs them under devices.manage
/// within the member's stores and the plan's device limit; the admin app counts them and disables any; every change is
/// on the tenant's audit chain, and the demo's shared restaurants stay as they are.
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class DeviceTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Path = "/api/backoffice/devices";

    private static readonly ConditionalWeakTable<HttpResponseMessage, string> _bodies = [];

    private readonly string _host = $"d-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _otherHost = $"e-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private WebApplicationFactory<Program> _api = null!;
    private Guid _tenant;
    private Guid _otherTenant;
    private Guid _chicago;
    private Guid _austin;
    private Guid _otherStore;
    private string _owner = string.Empty;
    private Guid _ownerId;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _api = sql.Api.WithWebHostBuilder(builder => builder.UseSetting("Demo:Enabled", "true"));
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "devices-a");
        _otherTenant = await TenantRows.AddPlacedTenantAsync(sql, "devices-b");
        await TenantRows.AddHostAsync(sql, _tenant, _host);
        await TenantRows.AddHostAsync(sql, _otherTenant, _otherHost);
        _chicago = await AddStoreAsync(_tenant, "chicago", "Chicago");
        _austin = await AddStoreAsync(_tenant, "austin", "Austin");
        _otherStore = await AddStoreAsync(_otherTenant, "pier", "Pier");
        _owner = SignInRows.NewEmail("owner");
        _ownerId = await SignInRows.AddAccountAsync(sql, _owner, _password);
        await SignInRows.AddOwnerAsync(sql, _tenant, _ownerId);
        await SignInRows.AddOwnerAsync(sql, _otherTenant, _ownerId);
    }

    public async ValueTask DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task The_owner_adds_devices_listed_by_store_and_name_and_audited()
    {
        using var owner = await SignedInAsync(_host, _owner);

        using var kiosk = await AddAsync(owner, _chicago, "kiosk", " Lobby kiosk ");
        using var pos = await AddAsync(owner, _austin, "pos", "Front counter");

        kiosk.StatusCode.ShouldBe(HttpStatusCode.Created);
        var added = await BodyAsync(kiosk);
        kiosk.Headers.ETag!.ToString().ShouldBe(added.GetProperty("etag").GetString());
        added.GetProperty("name").GetString().ShouldBe("Lobby kiosk");
        added.GetProperty("status").GetString().ShouldBe("unpaired");
        added.GetProperty("type").GetString().ShouldBe("kiosk");
        added.GetProperty("idleResetSeconds").GetInt32().ShouldBe(Device.DefaultIdleResetSeconds);
        var list = await ListAsync(owner);
        list.GetProperty("devices").EnumerateArray().Select(device => device.GetProperty("storeName").GetString() + "/" + device.GetProperty("name").GetString())
            .ShouldBe(["Austin/Front counter", "Chicago/Lobby kiosk"]);
        list.GetProperty("allowance").GetProperty("inUse").GetInt32().ShouldBe(2);
        list.GetProperty("allowance").GetProperty("max").GetInt32().ShouldBe(10);
        list.GetProperty("canChange").GetBoolean().ShouldBeTrue();
        list.GetProperty("readOnlyReason").ValueKind.ShouldBe(JsonValueKind.Null);
        (await ActionsAsync(added)).ShouldContain("device.added");
        (await VerifyAllAsync()).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("   ", "Name")]
    [InlineData(null, "Name")]
    [InlineData("Till\nFront", "Name")]
    [InlineData("other-store", "StoreId")]
    public async Task A_device_outside_the_rules_is_refused_by_field(string? name, string field)
    {
        using var owner = await SignedInAsync(_host, _owner);

        using var response = await AddAsync(owner, field == "StoreId" ? _otherStore : _chicago, "pos", name);

        await ShouldBeProblemAsync(response, HttpStatusCode.BadRequest, ErrorCatalogue.ValidationFailed.Code);
        (await BodyAsync(response)).GetProperty("errors").EnumerateObject().Select(error => error.Name).ShouldBe([field]);
    }

    [Fact]
    public async Task A_device_is_renamed_and_set_up_with_its_etag()
    {
        using var owner = await SignedInAsync(_host, _owner);
        var device = await BodyAsync(await AddAsync(owner, _chicago, "pos", "Till"));
        var etag = device.GetProperty("etag").GetString();

        using var missing = await UpdateAsync(owner, device, null, new { name = "Front till", allowCash = false, idleResetSeconds = 120, readerId = "tmr_ABC123" });
        using var changed = await UpdateAsync(owner, device, etag, new { name = "Front till", allowCash = false, idleResetSeconds = 120, readerId = "tmr_ABC123" });
        using var stale = await UpdateAsync(owner, device, etag, new { name = "Back till", allowCash = true, idleResetSeconds = 90 });

        await ShouldBeProblemAsync(missing, HttpStatusCode.PreconditionRequired, ErrorCatalogue.PreconditionRequired.Code);
        changed.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await BodyAsync(changed);
        body.GetProperty("name").GetString().ShouldBe("Front till");
        body.GetProperty("allowCash").GetBoolean().ShouldBeFalse();
        body.GetProperty("idleResetSeconds").GetInt32().ShouldBe(120);
        body.GetProperty("readerId").GetString().ShouldBe("tmr_ABC123");
        changed.Headers.ETag!.ToString().ShouldNotBe(etag);
        await ShouldBeProblemAsync(stale, HttpStatusCode.PreconditionFailed, ErrorCatalogue.PreconditionFailed.Code);
    }

    [Theory]
    [InlineData("", 90, null, "Name")]
    [InlineData("Till", 14, null, "IdleResetSeconds")]
    [InlineData("Till", 601, null, "IdleResetSeconds")]
    [InlineData("Till", 90, "reader 1", "ReaderId")]
    [InlineData(null, 90, null, "Name")]
    public async Task A_change_outside_the_rules_is_refused_by_field(string? name, int idle, string? readerId, string field)
    {
        using var owner = await SignedInAsync(_host, _owner);
        var device = await BodyAsync(await AddAsync(owner, _chicago, "kiosk", "Kiosk"));

        using var response = await UpdateAsync(owner, device, device.GetProperty("etag").GetString(), new { name, allowCash = true, idleResetSeconds = idle, readerId });

        await ShouldBeProblemAsync(response, HttpStatusCode.BadRequest, ErrorCatalogue.ValidationFailed.Code);
        (await BodyAsync(response)).GetProperty("errors").EnumerateObject().Select(error => error.Name).ShouldBe([field]);
    }

    [Fact]
    public async Task A_change_without_its_settings_names_each_missing_field()
    {
        using var owner = await SignedInAsync(_host, _owner);
        var device = await BodyAsync(await AddAsync(owner, _chicago, "kiosk", "Kiosk"));

        using var response = await UpdateAsync(owner, device, device.GetProperty("etag").GetString(), new { name = "Kiosk" });

        await ShouldBeProblemAsync(response, HttpStatusCode.BadRequest, ErrorCatalogue.ValidationFailed.Code);
        (await BodyAsync(response)).GetProperty("errors").EnumerateObject().Select(error => error.Name).ShouldBe(["AllowCash", "IdleResetSeconds"], ignoreOrder: true);
    }

    [Fact]
    public async Task Pairing_shows_a_code_once_keeps_only_its_hash_and_replaces_the_last_one()
    {
        using var owner = await SignedInAsync(_host, _owner);
        var device = await BodyAsync(await AddAsync(owner, _chicago, "pos", "Till"));
        var before = DateTimeOffset.UtcNow;

        var first = await BodyAsync(await PostAsync(owner, device, "pair"));
        using var secondResponse = await PostAsync(owner, device, "pair");
        secondResponse.Headers.CacheControl.ShouldNotBeNull().NoStore.ShouldBeTrue();
        var second = await BodyAsync(secondResponse);

        var code = second.GetProperty("code").GetString()!;
        code.Length.ShouldBe(8);
        code.All(character => "ABCDEFGHJKMNPQRSTUVWXYZ23456789".Contains(character)).ShouldBeTrue();
        code.ShouldNotBe(first.GetProperty("code").GetString());
        var expires = second.GetProperty("expiresAt").GetDateTimeOffset();
        expires.ShouldBeInRange(before.AddMinutes(15).AddSeconds(-5), DateTimeOffset.UtcNow.AddMinutes(15).AddSeconds(5));
        second.GetProperty("device").GetProperty("status").GetString().ShouldBe("unpaired");
        second.GetProperty("device").GetProperty("pairingCodeExpiresAt").GetDateTimeOffset().ShouldBe(expires);
        var stored = await StoredAsync(device);
        stored.PairingCodeHash.ShouldBe(SHA256.HashData(Encoding.ASCII.GetBytes(code)));
        (await ActionsAsync(device)).Count(action => action == "device.pair_code_issued").ShouldBe(2);
        (await AuditTextAsync()).ShouldNotContain(code);
        await PostAsync(owner, device, "disable");
        var hash = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(code)));
        var hashChanges = (await EntriesAsync(device))
            .Where(entry => entry.Changes is not null)
            .SelectMany(entry => JsonDocument.Parse(entry.Changes!).RootElement.EnumerateArray()
                .Where(field => field.GetProperty("field").GetString() == nameof(Device.PairingCodeHash))
                .Select(field => field.Clone()))
            .ToList();
        hashChanges.Count.ShouldBeGreaterThanOrEqualTo(3);
        hashChanges.ShouldAllBe(field => field.GetProperty("changed").GetBoolean());
        (await AuditTextAsync()).ShouldNotContain(hash);
    }

    [Fact]
    public async Task A_disabled_device_frees_its_place_and_pairing_brings_it_back()
    {
        using var owner = await SignedInAsync(_host, _owner);
        var device = await BodyAsync(await AddAsync(owner, _chicago, "pos", "Till"));
        await PostAsync(owner, device, "pair");

        using var disabled = await PostAsync(owner, device, "disable");
        using var again = await PostAsync(owner, device, "disable");

        disabled.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(disabled)).GetProperty("status").GetString().ShouldBe("disabled");
        (await BodyAsync(disabled)).GetProperty("pairingCodeExpiresAt").ValueKind.ShouldBe(JsonValueKind.Null);
        again.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await StoredAsync(device)).PairingCodeHash.ShouldBeNull();
        (await ListAsync(owner)).GetProperty("allowance").GetProperty("inUse").GetInt32().ShouldBe(0);
        (await ActionsAsync(device)).Count(action => action == "device.disabled").ShouldBe(1);

        using var paired = await PostAsync(owner, device, "pair");
        paired.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ListAsync(owner)).GetProperty("allowance").GetProperty("inUse").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task Devices_in_an_archived_store_stay_listed_so_their_places_can_be_freed_but_not_changed()
    {
        using var owner = await SignedInAsync(_host, _owner);
        var device = await BodyAsync(await AddAsync(owner, _austin, "kiosk", "Lobby"));
        await InTenantAsync(_tenant, async db =>
        {
            var store = await db.Stores.SingleAsync(store => store.Id == _austin, Token);
            store.ArchivedAtUtc = DateTime.UtcNow;
            return await db.SaveChangesAsync(Token);
        });

        var listed = await ListAsync(owner);
        using var renamed = await UpdateAsync(owner, device, device.GetProperty("etag").GetString(), new { name = "Hall", allowCash = true, idleResetSeconds = 90 });
        using var paired = await PostAsync(owner, device, "pair");
        using var disabled = await PostAsync(owner, device, "disable");
        using var pairedAgain = await PostAsync(owner, device, "pair");
        using var admin = await StaffAsync();
        var staffView = await (await admin.GetAsync(PlatformPath(_tenant), Token)).Content.ReadFromJsonAsync<JsonElement>(Token);

        listed.GetProperty("devices").EnumerateArray().Select(row => row.GetProperty("id").GetGuid()).ShouldContain(device.GetProperty("id").GetGuid());
        listed.GetProperty("devices").EnumerateArray().Single(row => row.GetProperty("id").GetGuid() == device.GetProperty("id").GetGuid())
            .GetProperty("storeArchived").GetBoolean().ShouldBeTrue();
        renamed.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        paired.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        disabled.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(disabled)).GetProperty("storeArchived").GetBoolean().ShouldBeTrue();
        staffView.GetProperty("devices").EnumerateArray().Single(row => row.GetProperty("id").GetGuid() == device.GetProperty("id").GetGuid())
            .GetProperty("storeArchived").GetBoolean().ShouldBeTrue();
        pairedAgain.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ListAsync(owner)).GetProperty("allowance").GetProperty("inUse").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task The_plan_limits_devices_that_are_not_disabled()
    {
        await SetPlanAsync(PlanKeys.Starter);
        using var owner = await SignedInAsync(_host, _owner);
        var first = await BodyAsync(await AddAsync(owner, _chicago, "pos", "One"));
        (await AddAsync(owner, _austin, "kiosk", "Two")).StatusCode.ShouldBe(HttpStatusCode.Created);

        using var third = await AddAsync(owner, _chicago, "pos", "Three");
        await PostAsync(owner, first, "disable");
        using var afterDisable = await AddAsync(owner, _chicago, "pos", "Three");
        using var backAgain = await PostAsync(owner, first, "pair");

        await ShouldBeProblemAsync(third, HttpStatusCode.Conflict, ErrorCatalogue.PlanLimitReached.Code);
        (await BodyAsync(third)).GetProperty("detail").GetString().ShouldBe("The Starter plan allows 2 devices. Disable one, or ask us about a larger plan.");
        afterDisable.StatusCode.ShouldBe(HttpStatusCode.Created);
        await ShouldBeProblemAsync(backAgain, HttpStatusCode.Conflict, ErrorCatalogue.PlanLimitReached.Code);
        (await StoredAsync(first)).Status.ShouldBe(DeviceStatus.Disabled);
    }

    [Fact]
    public async Task A_member_working_in_one_store_sees_and_changes_only_its_devices_against_the_whole_plan()
    {
        using var owner = await SignedInAsync(_host, _owner);
        await AddAsync(owner, _chicago, "pos", "Chicago till");
        var austin = await BodyAsync(await AddAsync(owner, _austin, "pos", "Austin till"));
        var email = SignInRows.NewEmail("manager");
        await AddStoreMemberAsync(email, _chicago, Permissions.Devices.Manage);
        using var manager = await SignedInAsync(_host, email);

        var list = await ListAsync(manager);
        using var addElsewhere = await AddAsync(manager, _austin, "kiosk", "Kiosk");
        using var disableElsewhere = await PostAsync(manager, austin, "disable");
        using var addOwn = await AddAsync(manager, _chicago, "kiosk", "Kiosk");

        list.GetProperty("devices").EnumerateArray().Select(device => device.GetProperty("name").GetString()).ShouldBe(["Chicago till"]);
        list.GetProperty("allowance").GetProperty("inUse").GetInt32().ShouldBe(2);
        await ShouldBeProblemAsync(addElsewhere, HttpStatusCode.BadRequest, ErrorCatalogue.ValidationFailed.Code);
        await ShouldBeProblemAsync(disableElsewhere, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
        addOwn.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await StoredAsync(austin)).Status.ShouldBe(DeviceStatus.Unpaired);
    }

    [Fact]
    public async Task A_member_without_devices_manage_is_refused()
    {
        var email = SignInRows.NewEmail("reports");
        var userId = await SignInRows.AddAccountAsync(sql, email, _password);
        await SignInRows.AddMemberWithRoleAsync(sql, _tenant, userId, systemKey: null, Permissions.Reports.Read);
        using var member = await SignedInAsync(_host, email);

        using var list = await member.GetAsync(Path, Token);
        using var add = await AddAsync(member, _chicago, "pos", "Till");

        await ShouldBeProblemAsync(list, HttpStatusCode.Forbidden, ErrorCatalogue.PermissionDenied.Code);
        await ShouldBeProblemAsync(add, HttpStatusCode.Forbidden, ErrorCatalogue.PermissionDenied.Code);
    }

    [Fact]
    public async Task A_shared_demo_restaurant_shows_its_devices_read_only()
    {
        using var owner = await SignedInAsync(_host, _owner);
        var device = await BodyAsync(await AddAsync(owner, _chicago, "pos", "Till"));
        await TenantRows.MarkSeededAsync(sql, _tenant);

        var list = await ListAsync(owner);
        using var add = await AddAsync(owner, _chicago, "pos", "Two");
        using var update = await UpdateAsync(owner, device, device.GetProperty("etag").GetString(), new { name = "New", allowCash = true, idleResetSeconds = 90 });
        using var disable = await PostAsync(owner, device, "disable");
        using var pair = await PostAsync(owner, device, "pair");

        list.GetProperty("canChange").GetBoolean().ShouldBeFalse();
        list.GetProperty("readOnlyReason").GetString().ShouldBe("This is a shared demo restaurant, so its devices can't be changed.");
        foreach (var response in (HttpResponseMessage[])[add, update, disable, pair])
        {
            await ShouldBeProblemAsync(response, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked.Code);
        }

        (await StoredAsync(device)).Name.ShouldBe("Till");
    }

    [Fact]
    public async Task Devices_switched_off_for_the_restaurant_show_read_only_and_turn_back_on()
    {
        using var owner = await SignedInAsync(_host, _owner);
        var device = await BodyAsync(await AddAsync(owner, _chicago, "pos", "Till"));
        await SetDisabledFeaturesAsync(TenantFeatures.Devices);

        var list = await ListAsync(owner);
        using var add = await AddAsync(owner, _chicago, "pos", "Two");
        using var update = await UpdateAsync(owner, device, device.GetProperty("etag").GetString(), new { name = "New", allowCash = true, idleResetSeconds = 90 });
        using var disable = await PostAsync(owner, device, "disable");
        using var pair = await PostAsync(owner, device, "pair");
        await SetDisabledFeaturesAsync();
        using var afterOn = await PostAsync(owner, device, "pair");

        list.GetProperty("devices").GetArrayLength().ShouldBe(1);
        list.GetProperty("canChange").GetBoolean().ShouldBeFalse();
        list.GetProperty("readOnlyReason").GetString().ShouldBe("Devices are switched off for this restaurant. Ask us to switch them back on.");
        foreach (var response in (HttpResponseMessage[])[add, update, disable, pair])
        {
            await ShouldBeProblemAsync(response, HttpStatusCode.Conflict, ErrorCatalogue.FeatureOff.Code);
        }

        afterOn.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Another_restaurants_device_is_not_found()
    {
        using var other = await SignedInAsync(_otherHost, _owner);
        var device = await BodyAsync(await AddAsync(other, _otherStore, "pos", "Pier till"));
        using var owner = await SignedInAsync(_host, _owner);

        using var disable = await PostAsync(owner, device, "disable");
        using var pair = await PostAsync(owner, device, "pair");

        await ShouldBeProblemAsync(disable, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
        await ShouldBeProblemAsync(pair, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
        (await ListAsync(owner)).GetProperty("devices").GetArrayLength().ShouldBe(0);
        (await StoredAsync(device, _otherTenant)).Status.ShouldBe(DeviceStatus.Unpaired);
    }

    [Theory]
    [InlineData("GET", "")]
    [InlineData("POST", "")]
    [InlineData("POST", "/00000000-0000-0000-0000-000000000001/pair")]
    public async Task Devices_need_a_session(string method, string suffix)
    {
        using var browser = SignInRows.Browser(sql.Api, _host);
        using var request = new HttpRequestMessage(new HttpMethod(method), Path + suffix)
        {
            Content = method == "POST" ? JsonContent.Create(new { storeId = _chicago, type = "pos", name = "Till" }) : null,
        };

        using var response = await browser.SendAsync(request, Token);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Platform_staff_count_a_tenants_devices_and_disable_any_on_its_chain()
    {
        using var owner = await SignedInAsync(_host, _owner);
        var device = await BodyAsync(await AddAsync(owner, _chicago, "pos", "Till"));
        await AddAsync(owner, _austin, "kiosk", "Kiosk");
        using var admin = await StaffAsync();

        using var list = await admin.GetAsync(PlatformPath(_tenant), Token);
        using var plan = await admin.GetAsync($"/api/platform/tenants/{_tenant}/plan", Token);
        using var disabled = await admin.PostAsync($"{PlatformPath(_tenant)}/{device.GetProperty("id").GetGuid()}/disable", null, Token);

        (await BodyAsync(list)).GetProperty("devices").EnumerateArray().Select(row => row.GetProperty("name").GetString()).ShouldBe(["Kiosk", "Till"]);
        (await BodyAsync(plan)).GetProperty("devices").GetInt32().ShouldBe(2);
        disabled.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(disabled)).GetProperty("status").GetString().ShouldBe("disabled");
        var entry = (await EntriesAsync(device)).Single(row => row.Action == "device.disabled");
        entry.ActorType.ShouldBe(ActorType.PlatformStaff);
        (await VerifyAllAsync()).ShouldBeEmpty();
        using var after = await admin.GetAsync($"/api/platform/tenants/{_tenant}/plan", Token);
        (await BodyAsync(after)).GetProperty("devices").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task Platform_staff_leave_shared_restaurants_and_other_tenants_devices_alone()
    {
        using var owner = await SignedInAsync(_host, _owner);
        var device = await BodyAsync(await AddAsync(owner, _chicago, "pos", "Till"));
        using var admin = await StaffAsync();

        using var wrongTenant = await admin.PostAsync($"{PlatformPath(_otherTenant)}/{device.GetProperty("id").GetGuid()}/disable", null, Token);
        using var unknownTenant = await admin.GetAsync(PlatformPath(Guid.NewGuid()), Token);
        await TenantRows.MarkSeededAsync(sql, _tenant);
        using var seeded = await admin.PostAsync($"{PlatformPath(_tenant)}/{device.GetProperty("id").GetGuid()}/disable", null, Token);

        await ShouldBeProblemAsync(wrongTenant, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
        await ShouldBeProblemAsync(unknownTenant, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
        await ShouldBeProblemAsync(seeded, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked.Code);
        (await StoredAsync(device)).Status.ShouldBe(DeviceStatus.Unpaired);
    }

    [Fact]
    public async Task Demo_admins_see_devices_and_disable_nothing()
    {
        using var owner = await SignedInAsync(_host, _owner);
        var device = await BodyAsync(await AddAsync(owner, _chicago, "pos", "Till"));
        using var demo = PlatformRows.Browser(_api);
        (await demo.PostAsync("/api/platform/auth/demo", null, Token)).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var list = await demo.GetAsync(PlatformPath(_tenant), Token);
        using var disable = await demo.PostAsync($"{PlatformPath(_tenant)}/{device.GetProperty("id").GetGuid()}/disable", null, Token);

        list.StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldBeProblemAsync(disable, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked.Code);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string PlatformPath(Guid tenant) => $"/api/platform/tenants/{tenant}/devices";

    private async Task<HttpClient> SignedInAsync(string host, string email)
    {
        var browser = SignInRows.Browser(_api, host);
        await SignInRows.SignedInAsync(browser, email, _password);
        return browser;
    }

    private async Task<HttpClient> StaffAsync()
    {
        var email = SignInRows.NewEmail("staff");
        var staff = await PlatformRows.AddStaffAsync(sql, email, _password);
        var (key, _) = await PlatformRows.AddMfaAsync(sql, staff);
        var admin = PlatformRows.Browser(_api);
        await PlatformRows.SignedInAsync(admin, email, _password, SignInRows.CodeFor(key, DateTimeOffset.UtcNow));
        return admin;
    }

    private static Task<HttpResponseMessage> AddAsync(HttpClient browser, Guid storeId, string type, string? name) =>
        browser.PostAsJsonAsync(Path, new { storeId, type, name }, Token);

    private static async Task<HttpResponseMessage> UpdateAsync(HttpClient browser, JsonElement device, string? etag, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"{Path}/{device.GetProperty("id").GetGuid()}") { Content = JsonContent.Create(body) };
        if (etag is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", etag);
        }

        return await browser.SendAsync(request, Token);
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient browser, JsonElement device, string action) =>
        browser.PostAsync($"{Path}/{device.GetProperty("id").GetGuid()}/{action}", null, Token);

    private static async Task<JsonElement> ListAsync(HttpClient browser)
    {
        using var response = await browser.GetAsync(Path, Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await BodyAsync(response);
    }

    /// <summary>A response's JSON body, read once and kept, so a test can check it more than once.</summary>
    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response)
    {
        if (!_bodies.TryGetValue(response, out var text))
        {
            text = await response.Content.ReadAsStringAsync(Token);
            _bodies.AddOrUpdate(response, text);
        }

        return JsonSerializer.Deserialize<JsonElement>(text);
    }

    private static async Task ShouldBeProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.ShouldBe(status);
        (await BodyAsync(response)).GetProperty("code").GetString().ShouldBe(code);
    }

    private async Task<Guid> AddStoreAsync(Guid tenantId, string slug, string name) =>
        await InTenantAsync(tenantId, async db =>
        {
            var store = new Store { Slug = slug, Name = name, TimeZone = "America/Chicago", TaxMarket = Market.US };
            db.Stores.Add(store);
            await db.SaveChangesAsync(Token);
            return store.Id;
        });

    private async Task AddStoreMemberAsync(string email, Guid storeId, params string[] permissions)
    {
        var userId = await SignInRows.AddAccountAsync(sql, email, _password);
        await InTenantAsync(_tenant, async db =>
        {
            var role = new Role { Name = $"Role {Guid.NewGuid():N}" };
            db.Roles.Add(role);
            db.RolePermissions.AddRange(permissions.Select(key => new RolePermission { RoleId = role.Id, PermissionKey = key }));
            var membership = new Membership { RoleId = role.Id, DisplayName = "Manager", UserId = userId, AllStores = false };
            db.Memberships.Add(membership);
            db.MembershipStores.Add(new MembershipStore { MembershipId = membership.Id, StoreId = storeId });
            await db.SaveChangesAsync(Token);
            return 0;
        });
    }

    private async Task SetDisabledFeaturesAsync(params string[] features)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var tenant = await db.Tenants.FindAsync([_tenant], Token);
        tenant!.DisabledFeatures = [.. features];
        await db.SaveChangesAsync(Token);
    }

    private async Task SetPlanAsync(string planKey)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var tenant = await db.Tenants.FindAsync([_tenant], Token);
        tenant!.PlanKey = planKey;
        await db.SaveChangesAsync(Token);
    }

    private Task<Device> StoredAsync(JsonElement device, Guid? tenantId = null) =>
        InTenantAsync(tenantId ?? _tenant, db => db.Devices.AsNoTracking().SingleAsync(row => row.Id == device.GetProperty("id").GetGuid(), Token));

    private async Task<List<string>> ActionsAsync(JsonElement device) =>
        [.. (await EntriesAsync(device)).Select(entry => entry.Action)];

    private async Task<List<AuditLogEntry>> EntriesAsync(JsonElement device)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        var key = device.GetProperty("id").GetGuid().ToString("D");
        return await scope.ServiceProvider.GetRequiredService<DemoDbContext>().AuditLog.AsNoTracking()
            .Where(entry => entry.TenantId == _tenant && entry.EntityType == nameof(Device) && entry.EntityKey == key)
            .OrderBy(entry => entry.Seq)
            .ToListAsync(Token);
    }

    private async Task<string> AuditTextAsync()
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        var rows = await scope.ServiceProvider.GetRequiredService<DemoDbContext>().AuditLog.AsNoTracking()
            .Where(entry => entry.TenantId == _tenant)
            .Select(entry => entry.Changes + "|" + entry.Reason)
            .ToListAsync(Token);
        return string.Join('\n', rows);
    }

    private async Task<IReadOnlyList<AuditChainBreak>> VerifyAllAsync()
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AuditChainVerifier>().VerifyAllAsync(Token);
    }

    private async Task<T> InTenantAsync<T>(Guid tenantId, Func<DemoDbContext, Task<T>> work)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        return await work(scope.ServiceProvider.GetRequiredService<DemoDbContext>());
    }
}
