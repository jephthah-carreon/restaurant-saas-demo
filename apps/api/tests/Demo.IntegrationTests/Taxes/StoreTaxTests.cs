using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Data;
using Demo.Data.Menus;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Access;
using Demo.Platform.Errors;
using Demo.Platform.Menus;
using Demo.Platform.Taxes;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.Taxes;

/// <summary>A store's taxes, as the back office reads and changes them (D10.5).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class StoreTaxTests(SqlServerFixture sql) : IAsyncLifetime
{
    private static readonly string[] _allKinds = ["preparedFood", "softDrink", "deliveryFee", "surcharge"];

    private readonly string _host = $"t-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private Guid _tenant;
    private Guid _chicago;
    private Guid _austin;
    private HttpClient _owner = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "store-taxes");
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
    public async Task A_new_store_charges_nothing_and_is_offered_the_presets_of_its_market()
    {
        var taxes = await TaxesAsync(_chicago);

        taxes.GetProperty("storeName").GetString().ShouldBe("Store chicago");
        taxes.GetProperty("pricesIncludeTax").GetBoolean().ShouldBeFalse();
        taxes.GetProperty("notice").GetString().ShouldBe("Demo rates, not tax advice.");
        taxes.GetProperty("taxes").GetArrayLength().ShouldBe(0);
        taxes.GetProperty("presets").EnumerateArray().Select(preset => preset.GetProperty("key").GetString()).ShouldBe(["chicago", "austin"]);
        taxes.GetProperty("canChange").GetBoolean().ShouldBeTrue();
        taxes.GetProperty("readOnlyReason").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Rates_go_by_the_date_on_the_stores_calendar_in_the_settings_and_the_price()
    {
        // Just after midnight in Sydney: the server's date and the store's trading day are still the day before.
        var now = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(1).AddHours(14), TimeSpan.Zero);
        var today = DateOnly.FromDateTime(now.UtcDateTime).AddDays(1);
        await TenantRows.ProvisionMenuAsync(sql, _tenant);
        var item = await InTenantAsync(async db =>
        {
            (await db.Stores.AsTracking().SingleAsync(store => store.Id == _austin, Ct)).TimeZone = "Australia/Sydney";
            db.TaxProfiles.Add(new TaxProfile { StoreId = _austin, ReceiptTitle = "Receipt" });
            db.TaxComponents.AddRange(From(new(2026, 1, 1), 0.08m), From(today, 0.09m), From(today.AddDays(1), 0.10m));
            var steak = db.MenuItems.Add(new MenuItem
            {
                Name = "Steak",
                BasePrice = 100m,
                TaxCategoryId = await db.TaxCategories.Where(category => category.Kind == TaxCategoryKind.PreparedFood).Select(category => category.Id).SingleAsync(Ct),
            }).Entity;
            var mains = db.Categories.Add(new Category { MenuId = await db.Menus.Select(menu => menu.Id).SingleAsync(Ct), Name = "Mains" }).Entity;
            db.CategoryItems.Add(new CategoryItem { CategoryId = mains.Id, MenuItemId = steak.Id });
            await db.SaveChangesAsync(Ct);
            return steak.Id;
        });
        await using var api = sql.Api.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(new FakeTimeProvider(now))));
        var email = SignInRows.NewEmail("member");
        await SignInRows.AddMemberWithRoleAsync(sql, _tenant, await SignInRows.AddAccountAsync(sql, email, _password), null, Permissions.Settings.Read);
        using var member = SignInRows.Browser(api, _host);
        await SignInRows.SignedInAsync(member, email, _password);

        var taxes = await TaxesAsync(_austin, member);
        using var quoted = await member.PostAsJsonAsync(
            "/api/storefront/austin/quote", new { orderType = "pickup", lines = new[] { new { menuItemId = item, quantity = 1, optionIds = Array.Empty<Guid>() } } }, Ct);

        taxes.GetProperty("today").GetString().ShouldBe(today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Rates(taxes).ShouldBe(["TX_SALES 9"]);
        quoted.StatusCode.ShouldBe(HttpStatusCode.OK, await quoted.Content.ReadAsStringAsync(Ct));
        (await BodyAsync(quoted)).GetProperty("tax").GetProperty("amount").GetInt64().ShouldBe(900);

        TaxComponent From(DateOnly date, decimal rate) => new()
        {
            StoreId = _austin,
            Code = "TX_SALES",
            Name = "Texas sales tax",
            Rate = rate,
            AppliesTo = [TaxCategoryKind.PreparedFood],
            EffectiveFrom = date,
        };
    }

    [Fact]
    public async Task A_preset_gives_one_store_its_rates_with_their_source_and_check_date()
    {
        using var applied = await PresetAsync(_chicago, "chicago");

        applied.StatusCode.ShouldBe(HttpStatusCode.OK, await applied.Content.ReadAsStringAsync(Ct));
        var body = await BodyAsync(applied);
        applied.Headers.ETag!.ToString().ShouldBe(Etag(body));
        Rates(body).ShouldBe(["IL_SALES 10.5", "CHI_RESTAURANT 0.5", "MPEA_FOOD 1", "CHI_SOFT_DRINK 3"]);
        var current = body.GetProperty("taxes")[3].GetProperty("current");
        Kinds(current).ShouldBe(["softDrink"]);
        current.GetProperty("checkedOn").GetString().ShouldBe("2026-12-23");
        current.GetProperty("sourceUrl").GetString()!.ShouldStartWith("https://");
        Rates(await TaxesAsync(_austin)).ShouldBeEmpty();
        (await VersionAsync(_chicago)).ShouldBe(1);
    }

    [Fact]
    public async Task A_scheduled_rate_waits_for_its_date_and_can_be_cancelled()
    {
        (await PresetAsync(_austin, "austin")).Dispose();
        var starts = (await TodayAsync(_austin)).AddDays(30);

        using var scheduled = await RateAsync(_austin, Rate("TX_SALES", 8.5m, starts));
        scheduled.StatusCode.ShouldBe(HttpStatusCode.OK, await scheduled.Content.ReadAsStringAsync(Ct));
        var tax = (await BodyAsync(scheduled)).GetProperty("taxes")[0];
        var change = tax.GetProperty("scheduled")[0];
        using var cancelled = await CancelAsync(_austin, change.GetProperty("id").GetGuid());

        tax.GetProperty("current").GetProperty("percent").GetDecimal().ShouldBe(8.25m);
        change.GetProperty("percent").GetDecimal().ShouldBe(8.5m);
        change.GetProperty("from").GetString().ShouldBe(starts.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        change.GetProperty("checkedOn").ValueKind.ShouldBe(JsonValueKind.Null);
        cancelled.StatusCode.ShouldBe(HttpStatusCode.OK, await cancelled.Content.ReadAsStringAsync(Ct));
        (await TaxesAsync(_austin)).GetProperty("taxes")[0].GetProperty("scheduled").GetArrayLength().ShouldBe(0);
        (await VersionAsync(_austin)).ShouldBe(3);
    }

    [Fact]
    public async Task A_rate_and_what_it_taxes_change_from_today_and_yesterday_keeps_its_own()
    {
        (await PresetAsync(_austin, "austin")).Dispose();
        var today = await TodayAsync(_austin);

        using var changed = await RateAsync(_austin, Rate("TX_SALES", 9.1234m, today, "surcharge", "preparedFood"));

        var current = (await BodyAsync(changed)).GetProperty("taxes")[0].GetProperty("current");
        current.GetProperty("percent").GetDecimal().ShouldBe(9.1234m);
        Kinds(current).ShouldBe(["preparedFood", "surcharge"]);
        var rates = await InTenantAsync(db => db.TaxComponents.Where(rate => rate.StoreId == _austin).ToListAsync(Ct));
        TaxComponent.InForce(rates, today.AddDays(-1)).Single().Rate.ShouldBe(0.0825m);
    }

    [Fact]
    public async Task Another_preset_replaces_todays_changes_and_ends_the_other_taxes()
    {
        (await PresetAsync(_chicago, "chicago")).Dispose();
        var today = await TodayAsync(_chicago);
        (await RateAsync(_chicago, Rate("IL_SALES", 11m, today))).Dispose();

        using var austin = await PresetAsync(_chicago, "austin");
        using var changedAustin = await RateAsync(_chicago, Rate("TX_SALES", 9m, today));
        using var austinAgain = await PresetAsync(_chicago, "austin");
        using var ended = await RateAsync(_chicago, Rate("IL_SALES", 11m, today));

        Rates(await BodyAsync(austin)).ShouldBe(["TX_SALES 8.25"]);
        Rates(await BodyAsync(changedAustin)).ShouldBe(["TX_SALES 9"]);
        austinAgain.StatusCode.ShouldBe(HttpStatusCode.OK, await austinAgain.Content.ReadAsStringAsync(Ct));
        Rates(await BodyAsync(austinAgain)).ShouldBe(["TX_SALES 8.25"]);
        (await ErrorFieldsAsync(ended)).ShouldBe(["Code"]);
    }

    [Fact]
    public async Task Each_change_is_audited_as_a_change_of_taxes_and_no_change_is_not()
    {
        (await PresetAsync(_austin, "austin")).Dispose();
        var today = await TodayAsync(_austin);
        using var changed = await RateAsync(_austin, Rate("TX_SALES", 9m, today));
        using var same = await RateAsync(_austin, Rate("TX_SALES", 9m, today));

        same.StatusCode.ShouldBe(HttpStatusCode.OK);
        same.Headers.ETag.ShouldBe(changed.Headers.ETag);
        var entries = await InTenantAsync(db => db.AuditLog.Where(entry => entry.Action == "taxes.settings_changed").ToListAsync(Ct));
        entries.Count.ShouldBe(2);
        entries.ShouldContain(entry => JsonSerializer.Serialize(entry, JsonSerializerOptions.Web).Contains("TX_SALES"));
    }

    [Fact]
    public async Task Changes_need_the_version_that_was_read()
    {
        var etag = Etag(await TaxesAsync(_chicago));
        (await PresetAsync(_chicago, "chicago", etag)).Dispose();

        using var missing = await PresetAsync(_chicago, "austin", "");
        using var stale = await PresetAsync(_chicago, "austin", etag);
        using var staleRate = await RateAsync(_chicago, Rate("IL_SALES", 11m, await TodayAsync(_chicago)), etag);

        await ShouldBeProblemAsync(missing, HttpStatusCode.PreconditionRequired, ErrorCatalogue.PreconditionRequired);
        await ShouldBeProblemAsync(stale, HttpStatusCode.PreconditionFailed, ErrorCatalogue.PreconditionFailed);
        await ShouldBeProblemAsync(staleRate, HttpStatusCode.PreconditionFailed, ErrorCatalogue.PreconditionFailed);
    }

    [Fact]
    public async Task First_presets_applied_at_the_same_moment_do_not_mix()
    {
        var etag = Etag(await TaxesAsync(_chicago));

        var responses = await Task.WhenAll(PresetAsync(_chicago, "chicago", etag), PresetAsync(_chicago, "austin", etag));

        responses.Select(response => response.StatusCode).Order().ShouldBe([HttpStatusCode.OK, HttpStatusCode.PreconditionFailed]);
        Rates(await TaxesAsync(_chicago)).Count.ShouldBeOneOf(1, 4);
    }

    [Fact]
    public async Task A_preset_waits_for_a_change_of_currency_and_then_has_to_fit_it()
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(Ct);
        await db.LockUntilCommitAsync(TenantMenus.LockName(_tenant), Ct);
        var tenant = (await db.Tenants.FindAsync([_tenant], Ct))!;
        (tenant.Market, tenant.Currency) = (Market.AU, "AUD");

        var preset = PresetAsync(_chicago, "chicago");
        await Task.WhenAny(preset, Task.Delay(TimeSpan.FromSeconds(1), Ct));
        await db.SaveChangesAsync(Ct);
        await transaction.CommitAsync(Ct);

        using var refused = await preset;
        (await ErrorFieldsAsync(refused)).ShouldBe(["Preset"]);
    }

    [Fact]
    public async Task A_rate_with_zeros_at_the_end_is_the_same_rate()
    {
        (await PresetAsync(_austin, "austin")).Dispose();

        using var changed = await RateAsync(_austin, Rate("TX_SALES", 8.5000000m, await TodayAsync(_austin)));

        Rates(await BodyAsync(changed)).ShouldBe(["TX_SALES 8.5"]);
    }

    [Fact]
    public async Task Wrong_values_are_named()
    {
        (await PresetAsync(_austin, "austin")).Dispose();
        var today = await TodayAsync(_austin);
        var current = (await TaxesAsync(_austin)).GetProperty("taxes")[0].GetProperty("current").GetProperty("id").GetGuid();

        using var empty = await RateAsync(_austin, new { });
        using var past = await RateAsync(_austin, Rate("TX_SALES", 9m, today.AddDays(-1)));
        using var far = await RateAsync(_austin, Rate("TX_SALES", 9m, today.AddYears(6)));
        using var high = await RateAsync(_austin, Rate("TX_SALES", 50.1m, today));
        using var precise = await RateAsync(_austin, Rate("TX_SALES", 8.12345m, today));
        using var nothing = await RateAsync(_austin, new { code = "TX_SALES", percent = 9m, from = today, appliesTo = Array.Empty<string>() });
        using var otherMarket = await PresetAsync(_austin, "sydney");
        using var started = await CancelAsync(_austin, current);

        (await ErrorFieldsAsync(empty)).ShouldBe(["Code", "Percent", "From", "AppliesTo"], ignoreOrder: true);
        (await ErrorFieldsAsync(past)).ShouldBe(["From"]);
        (await ErrorFieldsAsync(far)).ShouldBe(["From"]);
        (await ErrorFieldsAsync(high)).ShouldBe(["Percent"]);
        (await ErrorFieldsAsync(precise)).ShouldBe(["Percent"]);
        (await ErrorFieldsAsync(nothing)).ShouldBe(["AppliesTo"]);
        (await ErrorFieldsAsync(otherMarket)).ShouldBe(["Preset"]);
        await ShouldBeProblemAsync(started, HttpStatusCode.Conflict, ErrorCatalogue.Conflict);
        Rates(await TaxesAsync(_austin)).ShouldBe(["TX_SALES 8.25"]);
    }

    [Fact]
    public async Task A_tax_has_room_for_a_few_scheduled_changes()
    {
        (await PresetAsync(_austin, "austin")).Dispose();
        var today = await TodayAsync(_austin);
        for (var change = 1; change <= 5; change++)
        {
            (await RateAsync(_austin, Rate("TX_SALES", change, today.AddDays(change)))).Dispose();
        }

        using var many = await RateAsync(_austin, Rate("TX_SALES", 6m, today.AddDays(6)));
        using var again = await RateAsync(_austin, Rate("TX_SALES", 7m, today.AddDays(5)));

        (await ErrorFieldsAsync(many)).ShouldBe(["From"]);
        again.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Taxes_can_change_in_a_shared_demo_restaurant()
    {
        await TenantRows.MarkSeededAsync(sql, _tenant);

        using var applied = await PresetAsync(_chicago, "chicago");

        applied.StatusCode.ShouldBe(HttpStatusCode.OK, await applied.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task The_receipt_text_of_a_store_changes_and_is_audited()
    {
        await InAustraliaAsync();
        (await PresetAsync(_chicago, "sydney")).Dispose();

        using var changed = await ReceiptAsync(_chicago, new { title = " Tax invoice / Docket ", taxId = "12-345 678901" });

        changed.StatusCode.ShouldBe(HttpStatusCode.OK, await changed.Content.ReadAsStringAsync(Ct));
        var receipt = (await BodyAsync(changed)).GetProperty("receipt");
        (Text(receipt, "title"), Text(receipt, "taxIdLabel"), Text(receipt, "taxId")).ShouldBe(("Tax invoice / Docket", "ABN", "12 345 678 901"));
        receipt.GetProperty("canChange").GetBoolean().ShouldBeTrue();
        var entries = await InTenantAsync(db => db.AuditLog.Where(entry => entry.Action == "taxes.settings_changed").ToListAsync(Ct));
        entries.ShouldContain(entry => JsonSerializer.Serialize(entry, JsonSerializerOptions.Web).Contains("12 345 678 901"));

        using var again = await PresetAsync(_chicago, "sydney");
        Text((await BodyAsync(again)).GetProperty("receipt"), "taxId").ShouldBe("12 345 678 901", "the same preset keeps what the restaurant entered");
        using var cleared = await ReceiptAsync(_chicago, new { title = "Tax invoice", taxId = " " });
        (await BodyAsync(cleared)).GetProperty("receipt").GetProperty("taxId").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Wrong_receipt_text_is_named_and_a_store_without_taxes_has_none()
    {
        using var early = await ReceiptAsync(_austin, new { title = "Receipt" });
        (await PresetAsync(_austin, "austin")).Dispose();
        using var empty = await ReceiptAsync(_austin, new { title = " " });
        using var longTitle = await ReceiptAsync(_austin, new { title = new string('x', 41) });
        using var lines = await ReceiptAsync(_austin, new { title = "a\nb" });
        using var number = await ReceiptAsync(_austin, new { title = "Receipt", taxId = "12 345 678 901" });
        await InAustraliaAsync();
        (await PresetAsync(_chicago, "sydney")).Dispose();
        using var shortNumber = await ReceiptAsync(_chicago, new { title = "Tax invoice", taxId = "1234" });

        await ShouldBeProblemAsync(early, HttpStatusCode.Conflict, ErrorCatalogue.Conflict);
        (await ErrorFieldsAsync(empty)).ShouldBe(["Title"]);
        (await ErrorFieldsAsync(longTitle)).ShouldBe(["Title"]);
        (await ErrorFieldsAsync(lines)).ShouldBe(["Title"]);
        (await ErrorFieldsAsync(number)).ShouldBe(["TaxId"]);
        (await ErrorFieldsAsync(shortNumber)).ShouldBe(["TaxId"]);
    }

    [Fact]
    public async Task A_shared_demo_restaurant_keeps_its_receipt_text()
    {
        (await PresetAsync(_austin, "austin")).Dispose();
        await TenantRows.MarkSeededAsync(sql, _tenant);

        using var refused = await ReceiptAsync(_austin, new { title = "Mine" });

        await ShouldBeProblemAsync(refused, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked);
        var receipt = (await TaxesAsync(_austin)).GetProperty("receipt");
        receipt.GetProperty("canChange").GetBoolean().ShouldBeFalse();
        Text(receipt, "readOnlyReason")!.ShouldContain("shared demo restaurant");
        Text(receipt, "title").ShouldBe("Receipt");
    }

    [Fact]
    public async Task A_one_store_member_changes_only_their_own_store()
    {
        var (member, own, other) = await OneStoreMemberAsync(Permissions.Settings.Read, Permissions.Settings.Write);
        using var browser = member;

        using var applied = await PresetAsync(own, "austin", browser: browser);
        using var elsewhere = await PresetAsync(other, "austin", "\"AAAAAAAAAAA=\"", browser);

        applied.StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldBeProblemAsync(elsewhere, HttpStatusCode.NotFound, ErrorCatalogue.NotFound);
    }

    [Fact]
    public async Task Someone_who_can_only_read_settings_sees_why_they_cannot_change_taxes()
    {
        var (member, own, _) = await OneStoreMemberAsync(Permissions.Settings.Read);
        using var browser = member;

        var seen = await TaxesAsync(own, browser);
        using var refused = await PresetAsync(own, "austin", browser: browser);

        seen.GetProperty("canChange").GetBoolean().ShouldBeFalse();
        seen.GetProperty("readOnlyReason").GetString().ShouldBe("Your role can't change taxes.");
        await ShouldBeProblemAsync(refused, HttpStatusCode.Forbidden, ErrorCatalogue.PermissionDenied);
    }

    private static string? Text(JsonElement of, string property) => of.GetProperty(property).GetString();

    private Task<HttpResponseMessage> ReceiptAsync(Guid store, object body) => SendAsync(HttpMethod.Put, store, "receipt", body);

    /// <summary>Moves the restaurant, which has sold nothing yet, to Australia.</summary>
    private async Task InAustraliaAsync()
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        await db.Tenants.Where(row => row.Id == _tenant).ExecuteUpdateAsync(set => set.SetProperty(row => row.Currency, "AUD"), Ct);
        await InTenantAsync(async own =>
        {
            (await own.Stores.AsTracking().SingleAsync(row => row.Id == _chicago, Ct)).TaxMarket = Market.AU;
            return await own.SaveChangesAsync(Ct);
        });
    }

    private static string Path(Guid store) => $"/api/backoffice/stores/{store}/taxes";

    private static object Rate(string code, decimal percent, DateOnly from, params string[] appliesTo) =>
        new { code, percent, from, appliesTo = appliesTo.Length == 0 ? _allKinds : appliesTo };

    /// <summary>What the store charges today.</summary>
    private static List<string> Rates(JsonElement taxes) =>
        [.. taxes.GetProperty("taxes").EnumerateArray().Where(tax => tax.GetProperty("current").ValueKind != JsonValueKind.Null).Select(tax =>
            string.Create(CultureInfo.InvariantCulture, $"{tax.GetProperty("code").GetString()} {tax.GetProperty("current").GetProperty("percent").GetDecimal():0.####}"))];

    private static IEnumerable<string?> Kinds(JsonElement rate) => rate.GetProperty("appliesTo").EnumerateArray().Select(kind => kind.GetString());

    private static string Etag(JsonElement taxes) => taxes.GetProperty("etag").GetString()!;

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response) => await response.Content.ReadFromJsonAsync<JsonElement>(Ct);

    private static async Task<List<string>> ErrorFieldsAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync(Ct));
        return [.. (await BodyAsync(response)).GetProperty("errors").EnumerateObject().Select(field => field.Name)];
    }

    private static Task ShouldBeProblemAsync(HttpResponseMessage response, HttpStatusCode status, ErrorDefinition error) =>
        ProblemResponse.ShouldBeAsync(response, status, error.Code);

    private async Task<JsonElement> TaxesAsync(Guid store, HttpClient? browser = null)
    {
        using var response = await (browser ?? _owner).GetAsync(Path(store), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await BodyAsync(response);
    }

    private async Task<DateOnly> TodayAsync(Guid store) =>
        DateOnly.ParseExact((await TaxesAsync(store)).GetProperty("today").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private Task<int> VersionAsync(Guid store) =>
        InTenantAsync(db => db.TaxProfiles.Where(profile => profile.StoreId == store).Select(profile => profile.Version).SingleAsync(Ct));

    private Task<HttpResponseMessage> PresetAsync(Guid store, string preset, string? etag = null, HttpClient? browser = null) =>
        SendAsync(HttpMethod.Put, store, "preset", new { preset }, etag, browser);

    private Task<HttpResponseMessage> RateAsync(Guid store, object body, string? etag = null) =>
        SendAsync(HttpMethod.Put, store, "rates", body, etag);

    private Task<HttpResponseMessage> CancelAsync(Guid store, Guid rate) => SendAsync(HttpMethod.Delete, store, $"rates/{rate}");

    /// <summary>Sends a change under <paramref name="etag"/>, or under the version there now; an empty one sends none.</summary>
    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method, Guid store, string path, object? body = null, string? etag = null, HttpClient? browser = null)
    {
        etag ??= Etag(await TaxesAsync(store, browser));
        using var request = new HttpRequestMessage(method, $"{Path(store)}/{path}") { Content = body is null ? null : JsonContent.Create(body) };
        if (etag.Length > 0)
        {
            request.Headers.TryAddWithoutValidation("If-Match", etag);
        }

        return await (browser ?? _owner).SendAsync(request, Ct);
    }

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
