using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Demo.Data;
using Demo.Data.Menus;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.PlatformAuth;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Access;
using Demo.Platform.Errors;
using Demo.Platform.Payments;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Payments;

/// <summary>
/// Payment settings (D1.12d, D10.1): each tenant's payment account is the platform one for its market; each store's
/// methods by source, tips, delivery fee and surcharge change under the sensitive payments.settings.write, within the
/// member's stores, never from a support session; platform staff look at them; the shared restaurants stay as they are.
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class PaymentSettingsTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Path = "/api/backoffice/payments";
    private const string NeverSaved = "\"AAAAAAAAAAA=\"";

    private static readonly ConditionalWeakTable<HttpResponseMessage, string> _bodies = [];

    private readonly string _host = $"p-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private WebApplicationFactory<Program> _api = null!;
    private Guid _tenant;
    private Guid _otherTenant;
    private Guid _chicago;
    private Guid _austin;
    private Guid _otherStore;
    private string _owner = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _api = sql.Api.WithWebHostBuilder(builder => builder.UseSetting("Demo:Enabled", "true"));
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "payments-a");
        _otherTenant = await TenantRows.AddPlacedTenantAsync(sql, "payments-b");
        await TenantRows.AddHostAsync(sql, _tenant, _host);
        _chicago = await AddStoreAsync(_tenant, "chicago", "Chicago");
        _austin = await AddStoreAsync(_tenant, "austin", "Austin");
        _otherStore = await AddStoreAsync(_otherTenant, "pier", "Pier");
        _owner = SignInRows.NewEmail("owner");
        await SignInRows.AddOwnerAsync(sql, _tenant, await SignInRows.AddAccountAsync(sql, _owner, _password));
    }

    public async ValueTask DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task The_owner_sees_the_account_for_the_market_and_each_store_at_its_defaults()
    {
        using var owner = await SignedInAsync(_owner);

        var list = await ListAsync(owner);

        var account = list.GetProperty("account");
        account.GetProperty("market").GetString().ShouldBe("us");
        account.GetProperty("provider").GetString().ShouldBe("Stripe");
        account.GetProperty("mode").GetString().ShouldBe("test");
        account.GetProperty("currency").GetString().ShouldBe("USD");
        list.GetProperty("currency").GetString().ShouldBe("USD");
        list.GetProperty("notice").GetString().ShouldStartWith("Demo: payments go to the platform's test account.");
        list.GetProperty("canChange").GetBoolean().ShouldBeTrue();
        var stores = list.GetProperty("stores").EnumerateArray().ToList();
        stores.Select(store => store.GetProperty("storeName").GetString()).ShouldBe(["Austin", "Chicago"]);
        var austin = stores[0];
        austin.GetProperty("saved").GetBoolean().ShouldBeFalse();
        austin.GetProperty("etag").GetString().ShouldBe(NeverSaved);
        austin.GetProperty("webCard").GetBoolean().ShouldBeTrue();
        austin.GetProperty("kioskCard").GetBoolean().ShouldBeTrue();
        austin.GetProperty("tipsEnabled").GetBoolean().ShouldBeFalse();
        austin.GetProperty("tipPercentages").EnumerateArray().Select(tip => tip.GetInt32()).ShouldBe([10, 15, 20]);
        austin.GetProperty("surcharge").ValueKind.ShouldBe(JsonValueKind.Null);
        austin.GetProperty("deliveryFeeMinor").GetInt64().ShouldBe(0);
    }

    [Fact]
    public async Task Amounts_are_in_the_restaurants_currency_not_the_accounts_default()
    {
        await SetMarketAsync(_tenant, Market.AU, "NZD");
        using var owner = await SignedInAsync(_owner);

        var list = await ListAsync(owner);

        list.GetProperty("currency").GetString().ShouldBe("NZD");
        list.GetProperty("account").GetProperty("currency").GetString().ShouldBe("AUD");
    }

    [Fact]
    public async Task The_first_save_uses_the_never_saved_etag_and_later_saves_the_new_one()
    {
        using var owner = await SignedInAsync(_owner);

        using var first = await UpdateAsync(owner, _chicago, NeverSaved, Valid() with { TipsEnabled = true, TipPercentages = [18, 20, 25], DeliveryFeeMinor = 499 });

        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        var saved = await BodyAsync(first);
        saved.GetProperty("saved").GetBoolean().ShouldBeTrue();
        saved.GetProperty("storeName").GetString().ShouldBe("Chicago");
        first.Headers.ETag!.ToString().ShouldBe(saved.GetProperty("etag").GetString());
        var stored = await StoredAsync(_chicago);
        stored.TipsEnabled.ShouldBeTrue();
        stored.TipPercentages.ShouldBe([18, 20, 25]);
        stored.DeliveryFeeMinor.ShouldBe(499);
        var listed = (await ListAsync(owner)).GetProperty("stores").EnumerateArray().Single(store => store.GetProperty("storeId").GetGuid() == _chicago);
        listed.GetProperty("etag").GetString().ShouldBe(saved.GetProperty("etag").GetString());

        using var stale = await UpdateAsync(owner, _chicago, NeverSaved, Valid());
        await ShouldBeProblemAsync(stale, HttpStatusCode.PreconditionFailed, ErrorCatalogue.PreconditionFailed.Code);

        using var second = await UpdateAsync(owner, _chicago, saved.GetProperty("etag").GetString(), Valid() with { DeliveryFeeMinor = 150 });
        second.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await StoredAsync(_chicago)).DeliveryFeeMinor.ShouldBe(150);
        (await ActionsAsync()).ShouldBe(["payments.settings_changed", "payments.settings_changed"]);
    }

    [Fact]
    public async Task A_row_saved_after_the_never_saved_etag_was_read_answers_412()
    {
        using var owner = await SignedInAsync(_owner);
        await InTenantAsync(_tenant, async db =>
        {
            db.StorePaymentSettings.Add(StorePaymentSettings.Default(_chicago));
            return await db.SaveChangesAsync(Token);
        });

        using var late = await UpdateAsync(owner, _chicago, NeverSaved, Valid() with { DeliveryFeeMinor = 100 });

        await ShouldBeProblemAsync(late, HttpStatusCode.PreconditionFailed, ErrorCatalogue.PreconditionFailed.Code);
        (await StoredAsync(_chicago)).DeliveryFeeMinor.ShouldBe(0);
    }

    [Fact]
    public async Task A_save_records_each_changed_field_on_the_audit_chain()
    {
        using var owner = await SignedInAsync(_owner);

        (await UpdateAsync(owner, _chicago, NeverSaved, Valid() with { DeliveryFeeMinor = 499 })).Dispose();

        var changes = await ChangesAsync();
        changes.ShouldContain(nameof(StorePaymentSettings.DeliveryFeeMinor));
        changes.ShouldContain("499");
    }

    [Fact]
    public async Task A_never_saved_store_refuses_any_other_etag_and_a_change_needs_one()
    {
        using var owner = await SignedInAsync(_owner);

        using var wrong = await UpdateAsync(owner, _chicago, "\"AAAAAAAAAAE=\"", Valid());
        using var missing = await UpdateAsync(owner, _chicago, null, Valid());

        await ShouldBeProblemAsync(wrong, HttpStatusCode.PreconditionFailed, ErrorCatalogue.PreconditionFailed.Code);
        await ShouldBeProblemAsync(missing, HttpStatusCode.PreconditionRequired, ErrorCatalogue.PreconditionRequired.Code);
        (await StoredOrNullAsync(_chicago)).ShouldBeNull();
    }

    [Theory]
    [InlineData("no-web", "WebCard")]
    [InlineData("tips-empty", "TipPercentages")]
    [InlineData("tips-four", "TipPercentages")]
    [InlineData("tips-duplicate", "TipPercentages")]
    [InlineData("tips-zero", "TipPercentages")]
    [InlineData("tips-51", "TipPercentages")]
    [InlineData("tips-missing", "TipPercentages")]
    [InlineData("fee-negative", "DeliveryFeeMinor")]
    [InlineData("fee-10001", "DeliveryFeeMinor")]
    [InlineData("cash-missing", "PosCash")]
    public async Task Settings_outside_the_rules_are_refused_by_field(string scenario, string field)
    {
        using var owner = await SignedInAsync(_owner);
        var body = scenario switch
        {
            "no-web" => Valid() with { WebCard = false },
            "tips-empty" => Valid() with { TipPercentages = [] },
            "tips-four" => Valid() with { TipPercentages = [5, 10, 15, 20] },
            "tips-duplicate" => Valid() with { TipPercentages = [10, 10] },
            "tips-zero" => Valid() with { TipPercentages = [0, 10] },
            "tips-51" => Valid() with { TipPercentages = [51] },
            "tips-missing" => Valid() with { TipPercentages = null },
            "fee-negative" => Valid() with { DeliveryFeeMinor = -1 },
            "fee-10001" => Valid() with { DeliveryFeeMinor = 10_001 },
            _ => Valid() with { PosCash = null },
        };

        using var response = await UpdateAsync(owner, _chicago, NeverSaved, body);

        await ShouldBeProblemAsync(response, HttpStatusCode.BadRequest, ErrorCatalogue.ValidationFailed.Code);
        (await BodyAsync(response)).GetProperty("errors").EnumerateObject().Select(error => error.Name).ShouldBe([field]);
    }

    [Fact]
    public async Task The_limits_themselves_are_allowed()
    {
        using var owner = await SignedInAsync(_owner);

        using var response = await UpdateAsync(owner, _chicago, NeverSaved, Valid() with
        {
            WebWallets = false,
            TipPercentages = [1, 50],
            DeliveryFeeMinor = 10_000,
        });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_surcharge_is_saved_tidied_and_taken_away_again()
    {
        using var owner = await SignedInAsync(_owner);

        using var added = await UpdateAsync(owner, _chicago, NeverSaved, Valid() with { Surcharge = Surcharge("  Holiday surcharge ", 12.5m, false, "2027-01-01", "2026-12-25") });

        added.StatusCode.ShouldBe(HttpStatusCode.OK, await added.Content.ReadAsStringAsync(Token));
        var saved = await BodyAsync(added);
        var surcharge = saved.GetProperty("surcharge");
        (surcharge.GetProperty("name").GetString(), surcharge.GetProperty("percent").GetDecimal(), surcharge.GetProperty("onSundays").GetBoolean()).ShouldBe(("Holiday surcharge", 12.5m, false));
        surcharge.GetProperty("dates").EnumerateArray().Select(date => date.GetString()).ShouldBe(["2026-12-25", "2027-01-01"]);
        (await StoredAsync(_chicago)).SurchargeOn(new(2026, 12, 25)).ShouldBe(new StoreSurcharge("Holiday surcharge", 12.5m));
        (await ChangesAsync()).ShouldContain("Holiday surcharge");

        using var removed = await UpdateAsync(owner, _chicago, saved.GetProperty("etag").GetString(), Valid());

        (await BodyAsync(removed)).GetProperty("surcharge").ValueKind.ShouldBe(JsonValueKind.Null);
        (await StoredAsync(_chicago)).SurchargeOn(new(2026, 12, 25)).ShouldBeNull();
    }

    [Theory]
    [InlineData("name-blank", "Surcharge.Name")]
    [InlineData("name-long", "Surcharge.Name")]
    [InlineData("name-lines", "Surcharge.Name")]
    [InlineData("percent-zero", "Surcharge.Percent")]
    [InlineData("percent-over", "Surcharge.Percent")]
    [InlineData("percent-thirds", "Surcharge.Percent")]
    [InlineData("percent-missing", "Surcharge.Percent")]
    [InlineData("no-day", "Surcharge.OnSundays")]
    [InlineData("dates-twice", "Surcharge.Dates")]
    [InlineData("dates-many", "Surcharge.Dates")]
    public async Task A_surcharge_outside_the_rules_is_refused_by_field(string scenario, string field)
    {
        using var owner = await SignedInAsync(_owner);
        var body = scenario switch
        {
            "name-blank" => Surcharge(" ", 10, true),
            "name-long" => Surcharge(new string('a', 41), 10, true),
            "name-lines" => Surcharge("Sunday\nsurcharge", 10, true),
            "percent-zero" => Surcharge("Sunday", 0, true),
            "percent-over" => Surcharge("Sunday", 25.01m, true),
            "percent-thirds" => Surcharge("Sunday", 3.333m, true),
            "percent-missing" => Surcharge("Sunday", null, true),
            "no-day" => Surcharge("Sunday", 10, false),
            "dates-twice" => Surcharge("Sunday", 10, true, "2026-12-25", "2026-12-25"),
            _ => Surcharge("Sunday", 10, true, [.. Enumerable.Range(0, 41).Select(day => new DateOnly(2026, 1, 1).AddDays(day).ToString("O", CultureInfo.InvariantCulture))]),
        };

        using var response = await UpdateAsync(owner, _chicago, NeverSaved, Valid() with { Surcharge = body });

        await ShouldBeProblemAsync(response, HttpStatusCode.BadRequest, ErrorCatalogue.ValidationFailed.Code);
        (await BodyAsync(response)).GetProperty("errors").EnumerateObject().Select(error => error.Name).ShouldBe([field]);
        (await StoredOrNullAsync(_chicago)).ShouldBeNull();
    }

    [Fact]
    public async Task The_largest_surcharge_is_allowed()
    {
        using var owner = await SignedInAsync(_owner);
        string[] dates = [.. Enumerable.Range(0, 40).Select(day => new DateOnly(2026, 1, 1).AddDays(day).ToString("O", CultureInfo.InvariantCulture))];

        using var response = await UpdateAsync(owner, _chicago, NeverSaved, Valid() with { Surcharge = Surcharge(new string('a', 40), 25, true, dates) });

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Token));
    }

    [Fact]
    public async Task A_member_with_settings_read_sees_their_stores_read_only()
    {
        var email = SignInRows.NewEmail("manager");
        await AddStoreMemberAsync(email, _chicago, Permissions.Settings.Read);
        using var manager = await SignedInAsync(email);

        var list = await ListAsync(manager);
        using var change = await UpdateAsync(manager, _chicago, NeverSaved, Valid());

        list.GetProperty("stores").EnumerateArray().Select(store => store.GetProperty("storeName").GetString()).ShouldBe(["Chicago"]);
        list.GetProperty("canChange").GetBoolean().ShouldBeFalse();
        list.GetProperty("readOnlyReason").GetString().ShouldBe("Your role can't change payment settings.");
        await ShouldBeProblemAsync(change, HttpStatusCode.Forbidden, ErrorCatalogue.PermissionDenied.Code);
    }

    [Fact]
    public async Task A_member_changes_only_the_stores_they_work_in()
    {
        var email = SignInRows.NewEmail("payments");
        await AddStoreMemberAsync(email, _chicago, Permissions.Settings.Read, Permissions.Payments.SettingsWrite);
        using var member = await SignedInAsync(email);

        using var other = await UpdateAsync(member, _austin, NeverSaved, Valid());
        using var otherTenant = await UpdateAsync(member, _otherStore, NeverSaved, Valid());
        using var own = await UpdateAsync(member, _chicago, NeverSaved, Valid());

        await ShouldBeProblemAsync(other, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
        await ShouldBeProblemAsync(otherTenant, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
        own.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await StoredOrNullAsync(_austin)).ShouldBeNull();
    }

    [Fact]
    public async Task A_shared_demo_restaurant_shows_its_settings_but_keeps_them()
    {
        await TenantRows.MarkSeededAsync(sql, _tenant);
        using var owner = await SignedInAsync(_owner);

        var list = await ListAsync(owner);
        using var change = await UpdateAsync(owner, _chicago, NeverSaved, Valid());

        list.GetProperty("canChange").GetBoolean().ShouldBeFalse();
        list.GetProperty("readOnlyReason").GetString().ShouldBe("This is a shared demo restaurant, so its payment settings can't be changed.");
        await ShouldBeProblemAsync(change, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked.Code);
        (await StoredOrNullAsync(_chicago)).ShouldBeNull();
    }

    [Fact]
    public async Task A_support_session_reads_payment_settings_but_never_changes_them()
    {
        using var admin = await StaffAsync();
        using var started = await admin.PostAsJsonAsync("/api/platform/support-sessions", new { tenantId = _tenant, reason = "Ticket 2001" }, Token);
        var session = (await BodyAsync(started)).GetProperty("id").GetGuid();
        using var support = await SupportBrowserAsync(admin, session);

        var list = await ListAsync(support);
        using var readOnly = await UpdateAsync(support, _chicago, NeverSaved, Valid());
        using var allowed = await admin.PostAsJsonAsync($"/api/platform/support-sessions/{session}/allow-changes", new { reason = "The owner asked" }, Token);
        allowed.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using var stillRefused = await UpdateAsync(support, _chicago, NeverSaved, Valid());

        list.GetProperty("canChange").GetBoolean().ShouldBeFalse();
        await ShouldBeProblemAsync(readOnly, HttpStatusCode.Forbidden, ErrorCatalogue.SupportReadOnly.Code);
        await ShouldBeProblemAsync(stillRefused, HttpStatusCode.Forbidden, ErrorCatalogue.PermissionDenied.Code);
        SupportAccess.Granted.ShouldNotContain(Permissions.Payments.SettingsWrite);
        (await StoredOrNullAsync(_chicago)).ShouldBeNull();
    }

    [Fact]
    public async Task A_fee_typed_before_the_currency_changed_is_refused()
    {
        using var owner = await SignedInAsync(_owner);
        await SetMarketAsync(_tenant, Market.AU, "AUD");

        using var late = await UpdateAsync(owner, _chicago, NeverSaved, Valid() with { DeliveryFeeMinor = 500 });
        using var fresh = await UpdateAsync(owner, _chicago, NeverSaved, Valid() with { DeliveryFeeMinor = 500, Currency = "AUD" });

        await ShouldBeProblemAsync(late, HttpStatusCode.PreconditionFailed, ErrorCatalogue.PreconditionFailed.Code);
        fresh.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_fee_saved_while_the_currency_changes_waits_for_it()
    {
        using var owner = await SignedInAsync(_owner);
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(Token);
        await db.LockUntilCommitAsync(TenantMenus.LockName(_tenant), Token);

        var save = UpdateAsync(owner, _chicago, NeverSaved, Valid() with { DeliveryFeeMinor = 500 });
        (await Task.WhenAny(save, Task.Delay(TimeSpan.FromSeconds(3), Token))).ShouldNotBe(save);
        await db.Tenants.Where(row => row.Id == _tenant).ExecuteUpdateAsync(set => set.SetProperty(row => row.Currency, "AUD"), Token);
        await transaction.CommitAsync(Token);

        using var refused = await save;
        await ShouldBeProblemAsync(refused, HttpStatusCode.PreconditionFailed, ErrorCatalogue.PreconditionFailed.Code);
        (await StoredOrNullAsync(_chicago)).ShouldBeNull();
    }

    [Fact]
    public async Task Platform_staff_see_a_tenants_account_with_its_key_names_and_store_settings()
    {
        using var owner = await SignedInAsync(_owner);
        (await UpdateAsync(owner, _chicago, NeverSaved, Valid() with { DeliveryFeeMinor = 250 })).Dispose();
        await SetMarketAsync(_otherTenant, Market.AU, "NZD");
        using var admin = await StaffAsync();

        using var response = await admin.GetAsync($"/api/platform/tenants/{_tenant}/payments", Token);
        using var au = await admin.GetAsync($"/api/platform/tenants/{_otherTenant}/payments", Token);
        using var unknown = await admin.GetAsync($"/api/platform/tenants/{Guid.NewGuid()}/payments", Token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await BodyAsync(response);
        var account = body.GetProperty("account");
        account.GetProperty("providerAccountId").GetString().ShouldBe("acct_demo_us");
        account.GetProperty("secretKeyRef").GetString().ShouldBe("Payments:Stripe:US:SecretKey");
        account.GetProperty("webhookSecretRef").GetString().ShouldBe("Payments:Stripe:US:WebhookSecret");
        body.GetProperty("stores").EnumerateArray()
            .Select(store => (store.GetProperty("storeName").GetString(), store.GetProperty("deliveryFeeMinor").GetInt64()))
            .ShouldBe([("Austin", 0L), ("Chicago", 250L)]);
        var auBody = await BodyAsync(au);
        auBody.GetProperty("currency").GetString().ShouldBe("NZD");
        var auAccount = auBody.GetProperty("account");
        auAccount.GetProperty("market").GetString().ShouldBe("au");
        auAccount.GetProperty("currency").GetString().ShouldBe("AUD");
        await ShouldBeProblemAsync(unknown, HttpStatusCode.NotFound, ErrorCatalogue.NotFound.Code);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static object Surcharge(string name, decimal? percent, bool onSundays, params string[] dates) => new { name, percent, onSundays, dates };

    private static Settings Valid() => new(true, true, true, true, true, false, [10, 15, 20], 0, "USD");

    private async Task<HttpClient> SignedInAsync(string email)
    {
        var browser = SignInRows.Browser(_api, _host);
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

    private async Task<HttpClient> SupportBrowserAsync(HttpClient admin, Guid session)
    {
        using var handoff = await admin.PostAsync($"/api/platform/support-sessions/{session}/handoff", null, Token);
        handoff.StatusCode.ShouldBe(HttpStatusCode.OK);
        var url = new Uri((await BodyAsync(handoff)).GetProperty("url").GetString()!);
        var browser = SignInRows.Browser(_api, _host);
        using var exchanged = await browser.PostAsJsonAsync("/api/auth/support", new { code = url.Fragment["#code=".Length..] }, Token);
        exchanged.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        return browser;
    }

    private static async Task<HttpResponseMessage> UpdateAsync(HttpClient browser, Guid storeId, string? etag, Settings body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"{Path}/stores/{storeId}") { Content = JsonContent.Create(body) };
        if (etag is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", etag);
        }

        return await browser.SendAsync(request, Token);
    }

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

    private async Task SetMarketAsync(Guid tenantId, Market market, string currency)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var tenant = await db.Tenants.FindAsync([tenantId], Token);
        tenant!.Market = market;
        tenant.Currency = currency;
        await db.SaveChangesAsync(Token);
    }

    private async Task<StorePaymentSettings> StoredAsync(Guid storeId) => (await StoredOrNullAsync(storeId)).ShouldNotBeNull();

    private Task<StorePaymentSettings?> StoredOrNullAsync(Guid storeId) =>
        InTenantAsync(_tenant, db => db.StorePaymentSettings.AsNoTracking().SingleOrDefaultAsync(row => row.StoreId == storeId, Token));

    private async Task<List<string>> ActionsAsync()
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DemoDbContext>().AuditLog.AsNoTracking()
            .Where(entry => entry.TenantId == _tenant && entry.EntityType == nameof(StorePaymentSettings) && entry.Action.StartsWith("payments."))
            .OrderBy(entry => entry.Seq)
            .Select(entry => entry.Action)
            .ToListAsync(Token);
    }

    private async Task<string> ChangesAsync()
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        var rows = await scope.ServiceProvider.GetRequiredService<DemoDbContext>().AuditLog.AsNoTracking()
            .Where(entry => entry.TenantId == _tenant && entry.EntityType == nameof(StorePaymentSettings))
            .Select(entry => entry.Changes)
            .ToListAsync(Token);
        return string.Join('\n', rows);
    }

    private async Task<T> InTenantAsync<T>(Guid tenantId, Func<DemoDbContext, Task<T>> work)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        return await work(scope.ServiceProvider.GetRequiredService<DemoDbContext>());
    }

    private sealed record Settings(
        bool? WebCard,
        bool? WebWallets,
        bool? PosCash,
        bool? PosCard,
        bool? KioskCard,
        bool? TipsEnabled,
        int[]? TipPercentages,
        long? DeliveryFeeMinor,
        string? Currency,
        object? Surcharge = null);
}
