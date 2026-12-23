using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Demo.Data;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.PlatformAuth;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Access;
using Demo.Platform.Audit;
using Demo.Platform.Errors;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Stores;

/// <summary>Which orders a store takes and how fast it makes them, as the back office reads and changes it (D1.12a).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class StoreOrderingTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly string _host = $"o-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private Guid _tenant;
    private Guid _chicago;
    private Guid _austin;
    private HttpClient _owner = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "store-ordering");
        await TenantRows.AddHostAsync(sql, _tenant, _host);
        await TenantRows.AddStoreAsync(sql, _tenant, "chicago");
        await TenantRows.AddStoreAsync(sql, _tenant, "austin");
        var stores = await InTenantAsync(db => db.Stores.ToDictionaryAsync(store => store.Slug, store => store.Id, Ct));
        (_chicago, _austin) = (stores["chicago"], stores["austin"]);
        var email = SignInRows.NewEmail("owner");
        await SignInRows.AddOwnerAsync(sql, _tenant, await SignInRows.AddAccountAsync(sql, email, _password));
        _owner = await SignedInAsync(email);
    }

    public ValueTask DisposeAsync()
    {
        _owner.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task A_new_store_takes_pickup_and_in_store_orders()
    {
        var ordering = await OrderingAsync(_chicago);

        ordering.GetProperty("storeId").GetGuid().ShouldBe(_chicago);
        ordering.GetProperty("storeName").GetString().ShouldBe("Store chicago");
        Values(ordering).ShouldBe(Values(Settings()));
        ordering.GetProperty("canChange").GetBoolean().ShouldBeTrue();
        ordering.GetProperty("readOnlyReason").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Settings_are_saved_for_one_store_and_audited()
    {
        var wanted = Settings(("webPickup", false), ("webScheduledPickup", false), ("webDelivery", true), ("kioskPickup", false),
            ("prepMinutes", 35), ("slotMinutes", 30), ("ordersPerSlot", 4));

        using var saved = await SaveAsync(_chicago, wanted);

        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
        var body = await BodyAsync(saved);
        Values(body).ShouldBe(Values(wanted));
        saved.Headers.ETag!.ToString().ShouldBe(Etag(body));
        Values(await OrderingAsync(_chicago)).ShouldBe(Values(wanted));
        Values(await OrderingAsync(_austin)).ShouldBe(Values(Settings()));
        (await SaveAsync(_chicago, Settings(("webDelivery", true)))).Dispose();
        (await ActionsAsync()).ShouldBe(["storeOrderingSettings.created", "storeOrderingSettings.updated"]);
    }

    [Fact]
    public async Task Every_kind_of_order_can_be_off()
    {
        using var saved = await SaveAsync(_chicago, Settings([.. _switches.Select(name => (name, (JsonNode)false))]));

        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Saving_the_same_settings_again_changes_nothing()
    {
        using var first = await SaveAsync(_chicago, Settings());

        using var second = await SaveAsync(_chicago, Settings());

        second.StatusCode.ShouldBe(HttpStatusCode.OK);
        second.Headers.ETag.ShouldBe(first.Headers.ETag);
        (await ActionsAsync()).ShouldBe(["storeOrderingSettings.created"]);
    }

    [Fact]
    public async Task Changes_need_the_version_that_was_read()
    {
        var etag = Etag(await OrderingAsync(_chicago));
        using var saved = await SaveAsync(_chicago, Settings(("webDelivery", true)), etag);

        using var missing = await SaveAsync(_chicago, Settings(), "");
        using var stale = await SaveAsync(_chicago, Settings(), etag);

        saved.StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldBeProblemAsync(missing, HttpStatusCode.PreconditionRequired, ErrorCatalogue.PreconditionRequired);
        await ShouldBeProblemAsync(stale, HttpStatusCode.PreconditionFailed, ErrorCatalogue.PreconditionFailed);
        (await OrderingAsync(_chicago)).GetProperty("webDelivery").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task First_saves_at_the_same_moment_do_not_mix()
    {
        var etag = Etag(await OrderingAsync(_chicago));

        var responses = await Task.WhenAll(
            SaveAsync(_chicago, Settings(("prepMinutes", 30)), etag),
            SaveAsync(_chicago, Settings(("prepMinutes", 40)), etag),
            SaveAsync(_chicago, Settings(("prepMinutes", 50)), etag));

        responses.Select(response => response.StatusCode).Order()
            .ShouldBe([HttpStatusCode.OK, HttpStatusCode.PreconditionFailed, HttpStatusCode.PreconditionFailed]);
    }

    [Fact]
    public async Task Wrong_values_are_named()
    {
        using var empty = await SaveAsync(_chicago, new JsonObject());
        using var low = await SaveAsync(_chicago, Settings(("prepMinutes", 4), ("slotMinutes", 25), ("ordersPerSlot", 0)));
        using var high = await SaveAsync(_chicago, Settings(("prepMinutes", 121), ("slotMinutes", 90), ("ordersPerSlot", 101)));
        using var scheduledOnly = await SaveAsync(_chicago, Settings(("webPickup", false)));

        (await ErrorFieldsAsync(empty)).ShouldBe(
            ["WebPickup", "WebScheduledPickup", "WebDelivery", "WebTable", "PosDineIn", "PosPickup", "KioskDineIn", "KioskPickup", "PrepMinutes", "SlotMinutes", "OrdersPerSlot"],
            ignoreOrder: true);
        (await ErrorFieldsAsync(low)).ShouldBe(["PrepMinutes", "SlotMinutes", "OrdersPerSlot"], ignoreOrder: true);
        (await ErrorFieldsAsync(high)).ShouldBe(["PrepMinutes", "SlotMinutes", "OrdersPerSlot"], ignoreOrder: true);
        (await ErrorFieldsAsync(scheduledOnly)).ShouldBe(["WebScheduledPickup"]);
        (await ActionsAsync()).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("posDelivery")]
    [InlineData("kioskDelivery")]
    [InlineData("posScheduledPickup")]
    public async Task An_impossible_kind_of_order_cannot_be_switched_on(string name)
    {
        using var refused = await SaveAsync(_chicago, Settings((name, true)));

        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ActionsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_support_session_only_looks_until_changes_are_allowed()
    {
        var email = SignInRows.NewEmail("staff");
        var (key, _) = await PlatformRows.AddMfaAsync(sql, await PlatformRows.AddStaffAsync(sql, email, _password));
        using var admin = PlatformRows.Browser(sql.Api);
        await PlatformRows.SignedInAsync(admin, email, _password, SignInRows.CodeFor(key, DateTimeOffset.UtcNow));
        using var started = await admin.PostAsJsonAsync("/api/platform/support-sessions", new { tenantId = _tenant, reason = "Ticket 2001" }, Ct);
        var session = (await BodyAsync(started)).GetProperty("id").GetGuid();
        using var handoff = await admin.PostAsync($"/api/platform/support-sessions/{session}/handoff", null, Ct);
        var code = new Uri((await BodyAsync(handoff)).GetProperty("url").GetString()!).Fragment["#code=".Length..];
        using var support = SignInRows.Browser(sql.Api, _host);
        (await support.PostAsJsonAsync("/api/auth/support", new { code }, Ct)).Dispose();

        var looking = await OrderingAsync(_chicago, support);
        using var allowed = await admin.PostAsJsonAsync($"/api/platform/support-sessions/{session}/allow-changes", new { reason = "The owner asked" }, Ct);
        using var saved = await SaveAsync(_chicago, Settings(), browser: support);

        looking.GetProperty("canChange").GetBoolean().ShouldBeFalse();
        looking.GetProperty("readOnlyReason").GetString().ShouldBe("This support session can only look.");
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Ordering_can_change_in_a_shared_demo_restaurant()
    {
        await TenantRows.MarkSeededAsync(sql, _tenant);

        using var saved = await SaveAsync(_chicago, Settings(("webDelivery", true)));

        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
        (await BodyAsync(saved)).GetProperty("canChange").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task A_one_store_manager_changes_only_their_own_store()
    {
        var (manager, own, other) = await OneStoreMemberAsync(Permissions.Stores.Read, Permissions.Stores.HoursWrite);
        using var browser = manager;

        using var saved = await SaveAsync(own, Settings(), browser: browser);
        using var otherRead = await browser.GetAsync(Path(other), Ct);
        using var otherSave = await SaveAsync(other, Settings(), "\"AAAAAAAAAAA=\"", browser);

        saved.StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldBeProblemAsync(otherRead, HttpStatusCode.NotFound, ErrorCatalogue.NotFound);
        await ShouldBeProblemAsync(otherSave, HttpStatusCode.NotFound, ErrorCatalogue.NotFound);
    }

    [Fact]
    public async Task Someone_who_can_only_read_stores_sees_why_they_cannot_change_ordering()
    {
        var (reader, own, _) = await OneStoreMemberAsync(Permissions.Stores.Read);
        using var browser = reader;

        var ordering = await OrderingAsync(own, browser);
        using var refused = await SaveAsync(own, Settings(), browser: browser);

        ordering.GetProperty("canChange").GetBoolean().ShouldBeFalse();
        ordering.GetProperty("readOnlyReason").GetString().ShouldBe("Your role can't change ordering settings.");
        await ShouldBeProblemAsync(refused, HttpStatusCode.Forbidden, ErrorCatalogue.PermissionDenied);
    }

    private static readonly string[] _switches =
        ["webPickup", "webScheduledPickup", "webDelivery", "webTable", "posDineIn", "posPickup", "kioskDineIn", "kioskPickup"];

    private static readonly string[] _fields = [.. _switches, "prepMinutes", "slotMinutes", "ordersPerSlot"];

    private static string Path(Guid store) => $"/api/backoffice/stores/{store}/ordering";

    /// <summary>A new store's settings with these changes.</summary>
    private static JsonObject Settings(params (string Name, JsonNode Value)[] changes)
    {
        var settings = new JsonObject();
        foreach (var name in _switches)
        {
            settings[name] = name is not ("webDelivery" or "webTable");
        }

        (settings["prepMinutes"], settings["slotMinutes"], settings["ordersPerSlot"]) = (20, 15, 10);
        foreach (var (name, value) in changes)
        {
            settings[name] = value;
        }

        return settings;
    }

    private static List<string> Values(JsonObject settings) => [.. _fields.Select(name => $"{name} {settings[name]!.ToJsonString()}")];

    private static List<string> Values(JsonElement settings) => [.. _fields.Select(name => $"{name} {settings.GetProperty(name).GetRawText()}")];

    private static string Etag(JsonElement ordering) => ordering.GetProperty("etag").GetString()!;

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response) => await response.Content.ReadFromJsonAsync<JsonElement>(Ct);

    private static async Task<List<string>> ErrorFieldsAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        return [.. (await BodyAsync(response)).GetProperty("errors").EnumerateObject().Select(field => field.Name)];
    }

    private static Task ShouldBeProblemAsync(HttpResponseMessage response, HttpStatusCode status, ErrorDefinition error) =>
        ProblemResponse.ShouldBeAsync(response, status, error.Code);

    private async Task<JsonElement> OrderingAsync(Guid store, HttpClient? browser = null)
    {
        using var response = await (browser ?? _owner).GetAsync(Path(store), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await BodyAsync(response);
    }

    /// <summary>Saves under <paramref name="etag"/>, or under the version there now; an empty one sends none.</summary>
    private async Task<HttpResponseMessage> SaveAsync(Guid store, JsonObject body, string? etag = null, HttpClient? browser = null)
    {
        etag ??= Etag(await OrderingAsync(store, browser));
        using var request = new HttpRequestMessage(HttpMethod.Put, Path(store)) { Content = JsonContent.Create(body) };
        if (etag.Length > 0)
        {
            request.Headers.TryAddWithoutValidation("If-Match", etag);
        }

        return await (browser ?? _owner).SendAsync(request, Ct);
    }

    private Task<List<string>> ActionsAsync() => InTenantAsync(db => db.AuditLog
        .Where(entry => entry.ActorType == ActorType.StaffMember && entry.Action.StartsWith("storeOrdering"))
        .OrderBy(entry => entry.Action)
        .Select(entry => entry.Action)
        .ToListAsync(Ct));

    /// <summary>A member who works in one store, with that store and one they don't work in.</summary>
    private async Task<(HttpClient Browser, Guid Own, Guid Other)> OneStoreMemberAsync(params string[] permissions)
    {
        var email = SignInRows.NewEmail("member");
        var membership = await SignInRows.AddMemberWithRoleAsync(sql, _tenant, await SignInRows.AddAccountAsync(sql, email, _password), null, permissions);
        await InviteRows.LimitToFirstStoreAsync(sql, _tenant, membership);
        var own = await InTenantAsync(db => db.MembershipStores.Where(row => row.MembershipId == membership).Select(row => row.StoreId).SingleAsync(Ct));
        return (await SignedInAsync(email), own, own == _chicago ? _austin : _chicago);
    }

    private async Task<HttpClient> SignedInAsync(string email)
    {
        var browser = SignInRows.Browser(sql.Api, _host);
        await SignInRows.SignedInAsync(browser, email, _password);
        return browser;
    }

    private async Task<T> InTenantAsync<T>(Func<DemoDbContext, Task<T>> work)
    {
        await using var services = sql.CreateServices(TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);
        return await work(scope.ServiceProvider.GetRequiredService<DemoDbContext>());
    }
}
