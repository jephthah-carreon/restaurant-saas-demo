using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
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

/// <summary>A store's weekly hours and closeout hour, as the back office reads and changes them (D12.1, D8.1).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class StoreHoursTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly string _host = $"h-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private Guid _tenant;
    private Guid _chicago;
    private Guid _austin;
    private HttpClient _owner = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "store-hours");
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
    public async Task A_new_store_has_no_hours_and_closes_out_at_four()
    {
        var hours = await HoursAsync(_chicago);

        hours.GetProperty("storeId").GetGuid().ShouldBe(_chicago);
        hours.GetProperty("storeName").GetString().ShouldBe("Store chicago");
        hours.GetProperty("timeZone").GetString().ShouldBe("America/New_York");
        hours.GetProperty("closeoutHour").GetInt32().ShouldBe(4);
        hours.GetProperty("closeoutChange").ValueKind.ShouldBe(JsonValueKind.Null);
        Periods(hours).ShouldBeEmpty();
        hours.GetProperty("isOpen").GetBoolean().ShouldBeFalse();
        hours.GetProperty("canChange").GetBoolean().ShouldBeTrue();
        hours.GetProperty("readOnlyReason").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task A_week_with_split_shifts_and_a_late_night_is_saved_for_one_store()
    {
        using var saved = await SaveAsync(_chicago, Week(("tuesday", "17:00", "22:00"), ("tuesday", "11:30", "14:30"), ("sunday", "10:00", "02:00"), ("wednesday", "00:00", "00:00")));

        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
        var body = await BodyAsync(saved);
        Periods(body).ShouldBe(["tuesday 11:30-14:30", "tuesday 17:00-22:00", "wednesday 00:00-00:00", "sunday 10:00-02:00"]);
        saved.Headers.ETag!.ToString().ShouldBe(Etag(body));
        Periods(await HoursAsync(_chicago)).ShouldBe(Periods(body));
        Periods(await HoursAsync(_austin)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Hours_all_week_have_the_store_open_now()
    {
        using var saved = await SaveAsync(_chicago, AllWeek());

        (await BodyAsync(saved)).GetProperty("isOpen").GetBoolean().ShouldBeTrue();
        (await HoursAsync(_chicago)).GetProperty("isOpen").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task Only_what_changed_is_written_and_audited()
    {
        (await SaveAsync(_chicago, Week(("monday", "09:00", "17:00"), ("tuesday", "09:00", "17:00"), ("friday", "09:00", "17:00")))).Dispose();
        (await SaveAsync(_chicago, Week(("monday", "09:00", "17:00"), ("tuesday", "09:00", "21:00"), ("saturday", "10:00", "16:00")))).Dispose();

        Periods(await HoursAsync(_chicago)).ShouldBe(["monday 09:00-17:00", "tuesday 09:00-21:00", "saturday 10:00-16:00"]);
        (await ActionsAsync()).ShouldBe(
            ["storeOpeningPeriod.created", "storeOpeningPeriod.created", "storeOpeningPeriod.created", "storeOpeningPeriod.created", "storeOpeningPeriod.deleted", "storeOpeningPeriod.updated"]);
    }

    [Fact]
    public async Task A_new_closeout_hour_waits_for_the_next_trading_day()
    {
        using var saved = await SaveAsync(_chicago, new { closeoutHour = 6, periods = Array.Empty<object>() });

        var body = await BodyAsync(saved);
        body.GetProperty("closeoutHour").GetInt32().ShouldBe(6);
        var change = body.GetProperty("closeoutChange");
        change.GetProperty("currentHour").GetInt32().ShouldBe(4);
        var today = await InTenantAsync(async db => (await db.Stores.SingleAsync(store => store.Id == _chicago, Ct)).TradingDayAt(DateTime.UtcNow).BusinessDate);
        change.GetProperty("appliesOn").GetString().ShouldBe(today.AddDays(1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        (await ActionsAsync()).ShouldBe(["store.updated"]);
    }

    [Fact]
    public async Task Saving_the_same_hours_again_changes_nothing()
    {
        using var first = await SaveAsync(_chicago, AllWeek());

        using var second = await SaveAsync(_chicago, AllWeek());

        second.StatusCode.ShouldBe(HttpStatusCode.OK);
        second.Headers.ETag.ShouldBe(first.Headers.ETag);
    }

    [Fact]
    public async Task Changes_need_the_version_that_was_read()
    {
        var etag = Etag(await HoursAsync(_chicago));
        using var saved = await SaveAsync(_chicago, AllWeek(), etag);

        using var missing = await SaveAsync(_chicago, AllWeek(), "");
        using var stale = await SaveAsync(_chicago, Week(("monday", "09:00", "17:00")), etag);

        saved.Headers.ETag!.ToString().ShouldNotBe(etag);
        await ShouldBeProblemAsync(missing, HttpStatusCode.PreconditionRequired, ErrorCatalogue.PreconditionRequired);
        await ShouldBeProblemAsync(stale, HttpStatusCode.PreconditionFailed, ErrorCatalogue.PreconditionFailed);
        Periods(await HoursAsync(_chicago)).Count.ShouldBe(7);
    }

    [Fact]
    public async Task A_time_zone_changed_by_the_platform_makes_open_hours_stale()
    {
        var etag = Etag(await HoursAsync(_chicago));
        await InTenantAsync(async db =>
        {
            (await db.Stores.AsTracking().SingleAsync(store => store.Id == _chicago, Ct)).SetTradingDay("America/Chicago", 4, DateTime.UtcNow);
            return await db.SaveChangesAsync(Ct);
        });

        using var stale = await SaveAsync(_chicago, AllWeek(), etag);

        await ShouldBeProblemAsync(stale, HttpStatusCode.PreconditionFailed, ErrorCatalogue.PreconditionFailed);
        (await HoursAsync(_chicago)).GetProperty("timeZone").GetString().ShouldBe("America/Chicago");
    }

    [Fact]
    public async Task Hours_can_change_in_a_shared_demo_restaurant()
    {
        await TenantRows.MarkSeededAsync(sql, _tenant);

        using var saved = await SaveAsync(_chicago, AllWeek());

        saved.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(saved)).GetProperty("canChange").GetBoolean().ShouldBeTrue();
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

        var looking = await HoursAsync(_chicago, support);
        using var allowed = await admin.PostAsJsonAsync($"/api/platform/support-sessions/{session}/allow-changes", new { reason = "The owner asked" }, Ct);
        using var saved = await SaveAsync(_chicago, AllWeek(), browser: support);

        looking.GetProperty("canChange").GetBoolean().ShouldBeFalse();
        looking.GetProperty("readOnlyReason").GetString().ShouldBe("This support session can only look.");
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Saves_at_the_same_moment_do_not_mix()
    {
        var etag = Etag(await HoursAsync(_chicago));

        var responses = await Task.WhenAll(
            SaveAsync(_chicago, Week(("monday", "09:00", "17:00")), etag),
            SaveAsync(_chicago, Week(("tuesday", "09:00", "17:00")), etag),
            SaveAsync(_chicago, Week(("friday", "09:00", "17:00")), etag));

        responses.Select(response => response.StatusCode).Order()
            .ShouldBe([HttpStatusCode.OK, HttpStatusCode.PreconditionFailed, HttpStatusCode.PreconditionFailed]);
        Periods(await HoursAsync(_chicago)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Wrong_values_are_named()
    {
        using var empty = await SaveAsync(_chicago, new { });
        using var closeout = await SaveAsync(_chicago, new { closeoutHour = 12, periods = Array.Empty<object>() });
        using var times = await SaveAsync(_chicago, Week(("monday", "9am", "25:00"), ("tuesday", "09:00", "17:00")));
        using var noDay = await SaveAsync(_chicago, new { closeoutHour = 4, periods = new[] { new { opensAt = "09:00", closesAt = "17:00" } } });
        using var overlap = await SaveAsync(_chicago, Week(("monday", "09:00", "17:00"), ("monday", "16:00", "20:00")));
        using var many = await SaveAsync(
            _chicago, Week(("monday", "01:00", "02:00"), ("monday", "03:00", "04:00"), ("monday", "05:00", "06:00"), ("monday", "07:00", "08:00")));

        (await ErrorFieldsAsync(empty)).ShouldBe(["CloseoutHour", "Periods"], ignoreOrder: true);
        (await ErrorFieldsAsync(closeout)).ShouldBe(["CloseoutHour"]);
        (await ErrorFieldsAsync(times)).ShouldBe(["Periods[0].OpensAt", "Periods[0].ClosesAt"], ignoreOrder: true);
        (await ErrorFieldsAsync(noDay)).ShouldBe(["Periods[0].Day"]);
        (await ErrorFieldsAsync(overlap)).ShouldBe(["Periods[1].OpensAt"]);
        (await ErrorFieldsAsync(many)).ShouldBe(["Periods[3].Day"]);
        Periods(await HoursAsync(_chicago)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_one_store_manager_changes_only_their_own_store()
    {
        var (manager, own, other) = await OneStoreMemberAsync(Permissions.Stores.Read, Permissions.Stores.HoursWrite);
        using var browser = manager;

        using var saved = await SaveAsync(own, AllWeek(), browser: browser);
        using var otherHours = await browser.GetAsync(Path(other), Ct);
        using var otherSave = await SaveAsync(other, AllWeek(), "\"AAAAAAAAAAA=\"", browser);

        saved.StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldBeProblemAsync(otherHours, HttpStatusCode.NotFound, ErrorCatalogue.NotFound);
        await ShouldBeProblemAsync(otherSave, HttpStatusCode.NotFound, ErrorCatalogue.NotFound);
    }

    [Fact]
    public async Task Someone_who_can_only_read_stores_sees_why_they_cannot_change_the_hours()
    {
        var (reader, own, _) = await OneStoreMemberAsync(Permissions.Stores.Read);
        using var browser = reader;

        var hours = await HoursAsync(own, browser);
        using var refused = await SaveAsync(own, AllWeek(), browser: browser);

        hours.GetProperty("canChange").GetBoolean().ShouldBeFalse();
        hours.GetProperty("readOnlyReason").GetString().ShouldBe("Your role can't change opening hours.");
        await ShouldBeProblemAsync(refused, HttpStatusCode.Forbidden, ErrorCatalogue.PermissionDenied);
    }

    private static string Path(Guid store) => $"/api/backoffice/stores/{store}/hours";

    private static object Week(params (string Day, string Opens, string Closes)[] periods) =>
        new { closeoutHour = 4, periods = periods.Select(period => new { day = period.Day, opensAt = period.Opens, closesAt = period.Closes }).ToArray() };

    private static object AllWeek() =>
        Week([.. Enum.GetNames<DayOfWeek>().Select(day => (JsonNamingPolicy.CamelCase.ConvertName(day), "00:00", "00:00"))]);

    private static List<string> Periods(JsonElement hours) =>
        [.. hours.GetProperty("periods").EnumerateArray().Select(period =>
            $"{period.GetProperty("day").GetString()} {period.GetProperty("opensAt").GetString()}-{period.GetProperty("closesAt").GetString()}")];

    private static string Etag(JsonElement hours) => hours.GetProperty("etag").GetString()!;

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response) => await response.Content.ReadFromJsonAsync<JsonElement>(Ct);

    private static async Task<List<string>> ErrorFieldsAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        return [.. (await BodyAsync(response)).GetProperty("errors").EnumerateObject().Select(field => field.Name)];
    }

    private static Task ShouldBeProblemAsync(HttpResponseMessage response, HttpStatusCode status, ErrorDefinition error) =>
        ProblemResponse.ShouldBeAsync(response, status, error.Code);

    private async Task<JsonElement> HoursAsync(Guid store, HttpClient? browser = null)
    {
        using var response = await (browser ?? _owner).GetAsync(Path(store), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await BodyAsync(response);
    }

    /// <summary>Saves under <paramref name="etag"/>, or under the version there now; an empty one sends none.</summary>
    private async Task<HttpResponseMessage> SaveAsync(Guid store, object body, string? etag = null, HttpClient? browser = null)
    {
        etag ??= Etag(await HoursAsync(store, browser));
        using var request = new HttpRequestMessage(HttpMethod.Put, Path(store)) { Content = JsonContent.Create(body) };
        if (etag.Length > 0)
        {
            request.Headers.TryAddWithoutValidation("If-Match", etag);
        }

        return await (browser ?? _owner).SendAsync(request, Ct);
    }

    /// <summary>What the tenant's audit log says staff did to its stores and their hours.</summary>
    private Task<List<string>> ActionsAsync() => InTenantAsync(db => db.AuditLog
        .Where(entry => entry.ActorType == ActorType.StaffMember && entry.Action.StartsWith("store"))
        .Select(entry => entry.Action)
        .OrderBy(action => action)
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
