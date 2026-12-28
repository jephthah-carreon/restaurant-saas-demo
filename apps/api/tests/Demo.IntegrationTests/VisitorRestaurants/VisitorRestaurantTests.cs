using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Data;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.PlatformAuth;
using Demo.IntegrationTests.Sql;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.VisitorRestaurants;

/// <summary>
/// A demo admin's own restaurant (D1.2m, D10.2): one of twenty places, ready to order from, and there for nobody but the
/// visitor who made it. Its text keeps to the demo's rules (D21.1 (2)).
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed partial class VisitorRestaurantTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Mine = "/api/platform/visitor-restaurant";
    private const string Stores = "/api/storefront/stores";
    private const string Visit = "/api/auth/visit";
    private const string Tenants = "/api/platform/tenants";

    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    private readonly List<IDisposable> _open = [];
    private WebApplicationFactory<Program> _api = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _api = Api();
    }

    public async ValueTask DisposeAsync()
    {
        _open.ForEach(browser => browser.Dispose());
        await _api.DisposeAsync();
    }

    [Theory]
    [InlineData("US", "USD", 5)]
    [InlineData("AU", "AUD", 5)]
    public async Task A_demo_admin_gets_a_restaurant_that_takes_orders_at_once(string market, string currency, int categories)
    {
        var admin = await VisitorAsync();

        using var created = await CreateAsync(admin, "Corner Bistro", market);

        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var restaurant = await BodyAsync(created);
        restaurant.GetProperty("name").GetString().ShouldBe("Corner Bistro");
        restaurant.GetProperty("host").GetString().ShouldBe("demo-01.demo.localhost");
        restaurant.GetProperty("isReady").GetBoolean().ShouldBeTrue();
        restaurant.GetProperty("endsAt").GetDateTimeOffset().ShouldBe(_time.GetUtcNow().AddHours(24), TimeSpan.FromSeconds(5));

        var guest = await EnterAsync(admin);
        var store = (await BodyAsync(await guest.GetAsync(Stores, Ct))).GetProperty("stores").EnumerateArray().ShouldHaveSingleItem();
        var path = $"/api/storefront/{store.GetProperty("slug").GetString()}";
        var menu = await BodyAsync(await guest.GetAsync($"{path}/menu", Ct));
        menu.GetProperty("categories").GetArrayLength().ShouldBeGreaterThanOrEqualTo(categories);
        var item = menu.GetProperty("items").EnumerateArray()
            .First(row => row.GetProperty("modifierGroups").GetArrayLength() == 0);
        var cart = new { orderType = "pickup", lines = new[] { new { menuItemId = item.GetProperty("id").GetGuid(), quantity = 1 } } };
        var quote = await BodyAsync(await guest.PostAsJsonAsync($"{path}/quote", cart, Ct));
        var total = quote.GetProperty("total");
        total.GetProperty("currency").GetString().ShouldBe(currency);
        quote.GetRawText().ShouldContain("tax", Case.Insensitive);

        var sample = (await BodyAsync(await guest.GetAsync($"{path}/checkout", Ct))).GetProperty("sample");
        using var placed = await PlaceAsync(guest, path, new { cart, total, contact = sample.GetProperty("contact") });
        placed.StatusCode.ShouldBe(HttpStatusCode.Created, await placed.Content.ReadAsStringAsync(Ct));
        using var typed = await PlaceAsync(guest, path, new { cart, total, contact = new { name = "Real Person", email = "real@example.test", phone = "1" } });
        await ShouldBeProblemAsync(typed, HttpStatusCode.Forbidden, "demo.action_blocked");
    }

    [Fact]
    public async Task It_takes_500_orders_a_day()
    {
        var admin = await VisitorAsync();
        var tenant = (await CreatedAsync(admin)).GetProperty("tenantId").GetGuid();
        var guest = await EnterAsync(admin);
        (await OrderAsync(guest)).StatusCode.ShouldBe(HttpStatusCode.Created);
        await ExecuteAsync($"""
            EXEC sp_set_session_context N'TenantId', '{tenant}';
            DECLARE @columns nvarchar(max) = (
                SELECT STRING_AGG(CAST(QUOTENAME(name) AS nvarchar(max)), ',') FROM sys.columns
                WHERE object_id = OBJECT_ID('app.[Order]') AND is_computed = 0 AND system_type_id <> 189
                    AND name NOT IN ('Id', 'Number', 'CheckoutKey', 'TrackingTokenHash', 'EmailTokenHash'));
            EXEC ('INSERT INTO app.[Order] (Id, Number, ' + @columns + ') SELECT NEWID(), value, ' + @columns + ' FROM app.[Order], GENERATE_SERIES(2, 499)');
            """);

        using var last = await OrderAsync(guest);
        using var refused = await OrderAsync(guest);

        last.StatusCode.ShouldBe(HttpStatusCode.Created, await last.Content.ReadAsStringAsync(Ct));
        await ShouldBeProblemAsync(refused, HttpStatusCode.Conflict, "checkout.order_limit_reached");
        _time.Advance(TimeSpan.FromHours(1));
        (await OrderAsync(guest)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Its_creator_manages_it_as_the_owner()
    {
        var admin = await VisitorAsync();
        await CreatedAsync(admin);
        var browser = await EnterAsync(admin);

        (await browser.PostAsync("/api/auth/demo/owner", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var me = await BodyAsync(await browser.GetAsync("/api/backoffice/me", Ct));
        me.GetRawText().ShouldContain("Corner Bistro");
        (await browser.PostAsJsonAsync("/api/backoffice/menu/categories", new { name = "Specials" }, Ct)).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Theory]
    [InlineData("GET", Stores)]
    [InlineData("GET", "/api/storefront/main/menu")]
    [InlineData("GET", "/api/auth/csrf-token")]
    [InlineData("GET", "/api/backoffice/me")]
    [InlineData("GET", "/api/backoffice/menu")]
    [InlineData("POST", "/api/auth/demo/owner")]
    [InlineData("POST", "/api/auth/sign-in")]
    [InlineData("POST", "/hubs/storefront/negotiate?negotiateVersion=1")]
    [InlineData("POST", "/hubs/backoffice/negotiate?negotiateVersion=1")]
    [InlineData("POST", Visit)]
    public async Task Everyone_else_gets_the_answer_of_an_address_nobody_has(string method, string path)
    {
        var creator = await VisitorAsync();
        await CreatedAsync(creator);
        await EnterAsync(creator);
        var other = await VisitorAsync();
        await CreatedAsync(other);
        var otherBrowser = await EnterAsync(other, "demo-02.demo.localhost");
        var stolen = (await otherBrowser.SendAsync(new HttpRequestMessage(HttpMethod.Get, Stores), Ct)).RequestMessage!.Headers.GetValues("Cookie");

        var nobody = await SendAsync("demo-19.demo.localhost", method, path, null);
        var stranger = await SendAsync("demo-01.demo.localhost", method, path, null);
        var neighbour = await SendAsync("demo-01.demo.localhost", method, path, string.Join("; ", stolen));

        nobody.Status.ShouldBe(HttpStatusCode.NotFound);
        stranger.ShouldBe(nobody);
        neighbour.ShouldBe(nobody);
    }

    [Fact]
    public async Task A_link_opens_only_its_own_restaurant_and_only_for_a_minute()
    {
        var admin = await VisitorAsync();
        await CreatedAsync(admin);
        var other = await VisitorAsync();
        await CreatedAsync(other);
        var ordinary = await TenantRows.AddPlacedTenantAsync(sql, "ordinary");
        await TenantRows.AddHostAsync(sql, ordinary, "ordinary.demo.localhost");
        var code = await CodeAsync(admin);

        (await ExchangeAsync("demo-02.demo.localhost", code)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ExchangeAsync("ordinary.demo.localhost", code)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ExchangeAsync("demo-01.demo.localhost", code + "x")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ExchangeAsync("demo-01.demo.localhost", "nonsense")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var opened = await ExchangeAsync("demo-01.demo.localhost", code);
        opened.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var cookie = opened.Headers.GetValues("Set-Cookie").Single();
        cookie.ShouldStartWith("__Host-visitor=");
        cookie.ShouldContain("httponly", Case.Insensitive);
        cookie.ShouldContain("secure", Case.Insensitive);
        cookie.ShouldContain("samesite=strict", Case.Insensitive);

        _time.Advance(TimeSpan.FromSeconds(61));
        (await ExchangeAsync("demo-01.demo.localhost", code)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        // The code isn't a cookie either.
        (await SendAsync("demo-01.demo.localhost", "GET", Stores, $"__Host-visitor={code}")).Status.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_visit_ends_with_the_restaurants_day()
    {
        var admin = await VisitorAsync();
        await CreatedAsync(admin);
        _time.Advance(TimeSpan.FromMinutes(20));
        var browser = await EnterAsync(admin);

        _time.Advance(TimeSpan.FromHours(24) - TimeSpan.FromMinutes(21));
        (await browser.GetAsync(Stores, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        _time.Advance(TimeSpan.FromMinutes(2));
        (await browser.GetAsync(Stores, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Another_visitor_never_sees_it_in_the_admin_app_and_platform_staff_do()
    {
        var creator = await VisitorAsync();
        var id = (await CreatedAsync(creator)).GetProperty("tenantId").GetGuid();
        var other = await VisitorAsync();
        var staff = await StaffAsync();
        var owner = Uri.EscapeDataString("owner@demo-01.example.test");

        (string Method, string Path)[] calls =
        [
            ("GET", $"{Tenants}/{id}"), ("PUT", $"{Tenants}/{id}"), ("DELETE", $"{Tenants}/{id}"),
            ("POST", $"{Tenants}/{id}/suspend"), ("POST", $"{Tenants}/{id}/reactivate"),
            ("GET", $"{Tenants}/{id}/members"), ("GET", $"{Tenants}/{id}/stores"), ("GET", $"{Tenants}/{id}/devices"),
            ("GET", $"{Tenants}/{id}/plan"), ("GET", $"{Tenants}/{id}/payments"), ("PUT", $"{Tenants}/{id}/plan"),
            ("POST", $"{Tenants}/{id}/stores"), ("POST", $"{Tenants}/{id}/owners"), ("GET", $"/api/platform/users?email={owner}"),
        ];
        foreach (var (method, path) in calls)
        {
            var asked = await AskAsync(other, method, path);
            var unknown = await AskAsync(other, method, path.Replace(id.ToString(), Guid.NewGuid().ToString(), StringComparison.Ordinal).Replace("demo-01", "demo-19", StringComparison.Ordinal));
            asked.Status.ShouldBe(HttpStatusCode.NotFound, $"{method} {path}");
            asked.ShouldBe(unknown, $"{method} {path}");
        }

        (await SlugsAsync(other)).ShouldBeEmpty();
        (await SlugsAsync(creator)).ShouldBe(["demo-01"]);
        (await SlugsAsync(staff)).ShouldBe(["demo-01"]);
        (await creator.GetAsync($"{Tenants}/{id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await staff.GetAsync($"{Tenants}/{id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        using var support = await staff.PostAsJsonAsync("/api/platform/support-sessions", new { tenantId = id, reason = "A look" }, Ct);
        await ShouldBeProblemAsync(support, HttpStatusCode.Forbidden, "demo.action_blocked");
        using var peek = await other.PostAsJsonAsync("/api/platform/support-sessions", new { tenantId = id, reason = "A look" }, Ct);
        peek.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Only_staff_stop_it_and_start_it_again()
    {
        var creator = await VisitorAsync();
        var id = (await CreatedAsync(creator)).GetProperty("tenantId").GetGuid();
        var staff = await StaffAsync();

        await ShouldBeProblemAsync(await ActAsync(creator, $"{Tenants}/{id}/suspend"), HttpStatusCode.Forbidden, "demo.action_blocked");
        (await ActAsync(staff, $"{Tenants}/{id}/suspend")).StatusCode.ShouldBe(HttpStatusCode.OK);

        await ShouldBeProblemAsync(await ActAsync(creator, $"{Tenants}/{id}/reactivate"), HttpStatusCode.Forbidden, "demo.action_blocked");
        await ShouldBeProblemAsync(await creator.PostAsync($"{Mine}/link", null, Ct), HttpStatusCode.Conflict, "request.conflict");
        (await ActAsync(staff, $"{Tenants}/{id}/reactivate")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await creator.PostAsync($"{Mine}/link", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldBeProblemAsync(
            await staff.PostAsJsonAsync($"{Tenants}/{id}/owners", new { email = "new@example.test", displayName = "New Owner" }, Ct),
            HttpStatusCode.Forbidden, "demo.action_blocked");
    }

    [Fact]
    public async Task A_visitor_gets_one()
    {
        var admin = await VisitorAsync();
        var before = await BodyAsync(await admin.GetAsync(Mine, Ct));
        before.GetProperty("canCreate").GetBoolean().ShouldBeTrue();
        before.GetProperty("freePlaces").GetInt32().ShouldBe(20);
        before.GetProperty("restaurant").ValueKind.ShouldBe(JsonValueKind.Null);
        await CreatedAsync(admin);

        await ShouldBeProblemAsync(await CreateAsync(admin, "Second Bistro"), HttpStatusCode.Conflict, "demo.restaurant_used");

        var after = await BodyAsync(await admin.GetAsync(Mine, Ct));
        after.GetProperty("canCreate").GetBoolean().ShouldBeFalse();
        after.GetProperty("freePlaces").GetInt32().ShouldBe(19);
        after.GetProperty("restaurant").GetProperty("name").GetString().ShouldBe("Corner Bistro");
    }

    [Fact]
    public async Task Two_requests_of_one_visitor_at_once_make_one()
    {
        var admin = await VisitorAsync();
        await admin.GetAsync("/api/platform/auth/csrf-token", Ct);

        var answers = await Task.WhenAll(CreateAsync(admin, "First"), CreateAsync(admin, "Second"));

        // One that comes while the other is still setting it up helps to finish it, and gets the same restaurant.
        answers.ShouldContain(answer => answer.StatusCode == HttpStatusCode.Created);
        answers.ShouldAllBe(answer => answer.StatusCode == HttpStatusCode.Created || answer.StatusCode == HttpStatusCode.Conflict);
        (await CountAsync("SELECT COUNT(*) FROM platform.DemoSlot WHERE TenantId IS NOT NULL")).ShouldBe(1);
    }

    [Fact]
    public async Task Two_visitors_claiming_the_last_place_at_once_get_one_restaurant()
    {
        await FillPlacesAsync(19);
        var visitors = new[] { await VisitorAsync(), await VisitorAsync() };

        var answers = await Task.WhenAll(visitors.Select(visitor => CreateAsync(visitor, "Last Table")));

        answers.Select(answer => answer.StatusCode).ShouldBe([HttpStatusCode.Created, HttpStatusCode.Conflict], ignoreOrder: true);
        await ShouldBeProblemAsync(
            answers.Single(answer => answer.StatusCode == HttpStatusCode.Conflict), HttpStatusCode.Conflict, "demo.restaurants_full");
        (await CountAsync("SELECT COUNT(*) FROM platform.DemoSlot WHERE TenantId IS NULL")).ShouldBe(0);
        (await CountAsync("SELECT COUNT(*) FROM platform.Tenant WHERE Slug = 'demo-20'")).ShouldBe(1);
        var full = await BodyAsync(await (await VisitorAsync()).GetAsync(Mine, Ct));
        full.GetProperty("freePlaces").GetInt32().ShouldBe(0);
        full.GetProperty("canCreate").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task The_place_that_has_been_free_longest_goes_first()
    {
        await ExecuteAsync("UPDATE platform.DemoSlot SET ReleasedAtUtc = DATEADD(MINUTE, -CAST(RIGHT(Slug, 2) AS int), SYSUTCDATETIME())");

        (await CreatedAsync(await VisitorAsync())).GetProperty("host").GetString().ShouldBe("demo-20.demo.localhost");
    }

    [Fact]
    public async Task An_address_gets_one_a_day_and_a_refused_name_costs_nothing()
    {
        await _api.DisposeAsync();
        _api = Api(perDay: 1);
        var first = await VisitorAsync();
        await ShouldBeFieldAsync(await CreateAsync(first, "www.example.com"), "Name");
        await CreatedAsync(first);
        var second = await VisitorAsync();

        using var refused = await CreateAsync(second, "Corner Bistro");

        await ShouldBeProblemAsync(refused, HttpStatusCode.TooManyRequests, "request.rate_limited");
        refused.Headers.RetryAfter!.Delta!.Value.ShouldBeGreaterThan(TimeSpan.FromHours(23));
        (await CountAsync("SELECT COUNT(*) FROM platform.DemoSlot WHERE TenantId IS NOT NULL")).ShouldBe(1);
    }

    [Fact]
    public async Task Setting_up_again_finishes_a_restaurant_that_was_left_half_made()
    {
        var admin = await VisitorAsync();
        var visitor = await IdAsync("SELECT Id FROM platform.PlatformUser");
        await ExecuteAsync($"""
            DECLARE @id uniqueidentifier = NEWID(), @now datetime2 = '{_time.GetUtcNow():yyyy-MM-ddTHH:mm:ss}';
            INSERT platform.Tenant (Id, Slug, Name, Market, Currency, TimeZone, Status, IsSeeded, VisitorId, CreatedAtUtc, UpdatedAtUtc)
            VALUES (@id, 'demo-01', N'Half Made', 'US', 'USD', 'America/Chicago', 'Active', 0, '{visitor}', @now, @now);
            INSERT platform.TenantHost (Id, Host, TenantId, IsPrimary, CreatedAtUtc, UpdatedAtUtc) VALUES (NEWID(), 'demo-01.demo.localhost', @id, 1, @now, @now);
            INSERT platform.TenantPlacement (TenantId, DatabaseKey, Region, Tier, State, CreatedAtUtc, UpdatedAtUtc) VALUES (@id, 'main', 'local', 'Shared', 'Active', @now, @now);
            UPDATE platform.DemoSlot SET TenantId = @id, ClaimedAtUtc = @now WHERE Slug = 'demo-01';
            """);
        var half = (await BodyAsync(await admin.GetAsync(Mine, Ct)));
        half.GetProperty("restaurant").GetProperty("isReady").GetBoolean().ShouldBeFalse();
        half.GetProperty("canCreate").GetBoolean().ShouldBeTrue();
        await ShouldBeProblemAsync(await admin.PostAsync($"{Mine}/link", null, Ct), HttpStatusCode.Conflict, "request.conflict");

        using var again = await CreateAsync(admin, "Other Name");

        again.StatusCode.ShouldBe(HttpStatusCode.Created);
        var restaurant = await BodyAsync(again);
        restaurant.GetProperty("name").GetString().ShouldBe("Half Made");
        restaurant.GetProperty("isReady").GetBoolean().ShouldBeTrue();
        (await (await EnterAsync(admin)).GetAsync(Stores, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("A name that goes on for longer than it may")]
    [InlineData("Eat at www.example.com")]
    [InlineData("Call 312 555 0101 00")]
    [InlineData("<b>Bistro</b>")]
    [InlineData("Fucking good food")]
    public async Task A_name_keeps_to_the_demos_rules(string name)
    {
        var admin = await VisitorAsync();

        await ShouldBeFieldAsync(await CreateAsync(admin, name), "Name");

        (await CountAsync("SELECT COUNT(*) FROM platform.Tenant")).ShouldBe(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Renaming_a_restaurant_in_the_admin_app_keeps_to_them_too(bool shared)
    {
        var admin = await VisitorAsync();
        Guid id;
        if (shared)
        {
            id = await TenantRows.AddPlacedTenantAsync(sql, "shared");
            await TenantRows.MarkSeededAsync(sql, id);
        }
        else
        {
            id = (await CreatedAsync(admin)).GetProperty("tenantId").GetGuid();
        }

        var tenant = await BodyAsync(await admin.GetAsync($"{Tenants}/{id}", Ct));

        async Task<HttpResponseMessage> RenameAsync(string name)
        {
            using var request = new HttpRequestMessage(HttpMethod.Put, $"{Tenants}/{id}")
            {
                Content = JsonContent.Create(new
                {
                    name,
                    market = tenant.GetProperty("market").GetString(),
                    currency = tenant.GetProperty("currency").GetString(),
                    timeZone = tenant.GetProperty("timeZone").GetString(),
                }),
            };
            request.Headers.TryAddWithoutValidation("If-Match", tenant.GetProperty("etag").GetString());
            return await admin.SendAsync(request, Ct);
        }

        await ShouldBeFieldAsync(await RenameAsync("Eat at www.example.com"), "Name");
        await ShouldBeFieldAsync(await RenameAsync(new string('a', 41)), "Name");
        (await BodyAsync(await RenameAsync("Corner\u202E Cafe\u200B"))).GetProperty("name").GetString().ShouldBe("Corner Cafe");
        // The entry outlives a visitor's restaurant, so it doesn't hold what the visitor typed.
        await using var services = JobServices();
        await using var scope = services.CreateAsyncScope();
        var key = id.ToString("D");
        var entry = await scope.ServiceProvider.GetRequiredService<DemoDbContext>().AuditLog
            .SingleAsync(row => row.Action == "tenant.updated" && row.EntityKey == key, Ct);
        entry.Changes!.Contains("Corner Cafe", StringComparison.Ordinal).ShouldBe(shared);
        entry.Changes.Contains("Corner Bistro", StringComparison.Ordinal).ShouldBeFalse();
    }

    [Fact]
    public async Task Text_in_its_back_office_keeps_to_the_demos_rules()
    {
        var owner = await OwnerAsync();
        var menu = await BodyAsync(await owner.GetAsync("/api/backoffice/menu", Ct));
        var category = menu.GetProperty("categories")[0].GetProperty("id").GetGuid();
        var food = menu.GetProperty("taxCategories")[0].GetProperty("id").GetGuid();
        var store = (await BodyAsync(await owner.GetAsync("/api/backoffice/me", Ct))).GetProperty("stores").GetProperty("open")[0].GetProperty("id").GetGuid();

        object Item(string name, string? description = null) =>
            new { name, description, basePrice = new { amount = 5, currency = "USD" }, taxCategoryId = food, categoryIds = new[] { category }, modifierGroups = Array.Empty<object>(), dietaryTags = Array.Empty<string>() };
        object Group(string name, string? kitchenName, string option) =>
            new { name, kitchenName, minSelections = 0, maxSelections = 1, options = new[] { new { name = option, priceDelta = new { amount = 0, currency = "USD" }, isDefault = false } } };
        const string Link = "See www.example.com";
        (string Path, object Body, string Field)[] refused =
        [
            ("/api/backoffice/menu/categories", new { name = Link }, "Name"),
            ("/api/backoffice/menu/categories", new { name = new string('a', 41) }, "Name"),
            ("/api/backoffice/menu/items", Item(Link), "Name"),
            ("/api/backoffice/menu/items", Item("Soup", Link), "Description"),
            ("/api/backoffice/menu/items", Item("Soup", new string('a', 161)), "Description"),
            ("/api/backoffice/menu/modifier-groups", Group(Link, null, "Large"), "Name"),
            ("/api/backoffice/menu/modifier-groups", Group("Size", Link, "Large"), "KitchenName"),
            ("/api/backoffice/menu/modifier-groups", Group("Size", null, Link), "Options[0].Name"),
            ($"/api/backoffice/stores/{store}/tables", new { name = "a.com" }, "Name"),
            ("/api/backoffice/devices", new { storeId = store, type = "pos", name = Link }, "Name"),
            ("/api/backoffice/promo-codes", new { code = "FUCK10", percent = 10 }, "Code"),
        ];
        foreach (var (path, body, field) in refused)
        {
            await ShouldBeFieldAsync(await owner.PostAsJsonAsync(path, body, Ct), field);
        }

        var receipt = $"/api/backoffice/stores/{store}/taxes/receipt";
        await ShouldBeFieldAsync(await PutAsync(owner, receipt, new { title = Link, taxId = "" }), "Title");
        await ShouldBeFieldAsync(await PutAsync(owner, receipt, new { title = "Tax invoice", taxId = "www.example.com" }), "TaxId");
        (await owner.PostAsJsonAsync("/api/backoffice/menu/items", Item("Soup", new string('a', 160)), Ct)).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await owner.PostAsJsonAsync("/api/backoffice/menu/modifier-groups", Group("Size", null, "Large"), Ct)).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task A_business_number_isnt_taken_for_a_phone_number()
    {
        var owner = await OwnerAsync("AU");
        var store = (await BodyAsync(await owner.GetAsync("/api/backoffice/me", Ct))).GetProperty("stores").GetProperty("open")[0].GetProperty("id").GetGuid();

        using var saved = await PutAsync(owner, $"/api/backoffice/stores/{store}/taxes/receipt", new { title = "Tax invoice", taxId = "51 824 753 556" });

        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task It_takes_no_photos_invites_or_new_security_rules()
    {
        var owner = await OwnerAsync();
        (await BodyAsync(await owner.GetAsync("/api/backoffice/menu", Ct))).GetProperty("canUploadPhotos").GetBoolean().ShouldBeFalse();
        using var photo = new ByteArrayContent([1, 2, 3]);
        photo.Headers.ContentType = new("application/octet-stream");

        await ShouldBeProblemAsync(await owner.PostAsync("/api/backoffice/menu/images", photo, Ct), HttpStatusCode.Forbidden, "demo.action_blocked");
        await ShouldBeProblemAsync(
            await owner.PostAsJsonAsync("/api/backoffice/staff/invites", new { email = "a@example.test", displayName = "A", roleId = Guid.NewGuid(), allStores = true, storeIds = Array.Empty<Guid>() }, Ct),
            HttpStatusCode.Forbidden, "demo.action_blocked");
        await ShouldBeProblemAsync(
            await owner.PutAsJsonAsync("/api/backoffice/settings/security", new { requireStaffMfa = true }, Ct), HttpStatusCode.Forbidden, "demo.action_blocked");
    }

    [Fact]
    public async Task Only_demo_admins_have_one()
    {
        var staff = await StaffAsync();

        (await staff.GetAsync(Mine, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await CreateAsync(staff, "Corner Bistro")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await staff.PostAsync($"{Mine}/link", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private static async Task<(HttpStatusCode Status, string Code)> AskAsync(HttpClient admin, string method, string path)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        request.Headers.IfMatch.Add(new EntityTagHeaderValue("\"AAAAAAAAB9E=\""));
        object? body = (method, path[(path.LastIndexOf('/') + 1)..]) switch
        {
            ("PUT", "plan") => new { plan = "standard", features = Array.Empty<string>() },
            ("PUT", _) => new { name = "Mine now", market = "US", currency = "USD", timeZone = "America/Chicago" },
            ("POST", "stores") => new { slug = "second", name = "Second", timeZone = "America/Chicago", taxMarket = "US" },
            ("POST", "owners") => new { email = "new@example.test", displayName = "New Owner" },
            _ => null,
        };
        request.Content = body is null ? null : JsonContent.Create(body);

        using var response = await admin.SendAsync(request, Ct);
        var answer = await response.Content.ReadAsStringAsync(Ct);
        return (response.StatusCode, JsonDocument.Parse(answer).RootElement.TryGetProperty("code", out var code) ? code.GetString()! : answer);
    }

    /// <summary>Sends an action with the tenant's current ETag.</summary>
    private static async Task<HttpResponseMessage> ActAsync(HttpClient admin, string path)
    {
        var tenant = await BodyAsync(await admin.GetAsync(path[..path.LastIndexOf('/')], Ct));
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.TryAddWithoutValidation("If-Match", tenant.GetProperty("etag").GetString());
        return await admin.SendAsync(request, Ct);
    }

    private static async Task<HttpResponseMessage> PutAsync(HttpClient owner, string path, object body)
    {
        var taxes = await BodyAsync(await owner.GetAsync(path[..path.LastIndexOf('/')], Ct));
        using var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(body) };
        if (taxes.TryGetProperty("etag", out var etag))
        {
            request.Headers.TryAddWithoutValidation("If-Match", etag.GetString());
        }

        return await owner.SendAsync(request, Ct);
    }

    private WebApplicationFactory<Program> Api(int perDay = 1_000_000) => sql.Api.WithWebHostBuilder(builder =>
    {
        builder.UseSetting("Demo:Enabled", "true");
        builder.UseSetting("RateLimits:VisitorRestaurantsPerIpPerDay", perDay.ToString(CultureInfo.InvariantCulture));
        builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(_time));
    });

    private async Task<HttpClient> VisitorAsync()
    {
        var admin = Keep(PlatformRows.Browser(_api));
        (await admin.PostAsync("/api/platform/auth/demo", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        return admin;
    }

    private async Task<HttpClient> StaffAsync()
    {
        var (email, password) = (SignInRows.NewEmail("staff"), SignInRows.NewPassword());
        var id = await PlatformRows.AddStaffAsync(sql, email, password);
        var (key, _) = await PlatformRows.AddMfaAsync(sql, id);
        var staff = Keep(PlatformRows.Browser(_api));
        await PlatformRows.SignedInAsync(staff, email, password, SignInRows.CodeFor(key, _time.GetUtcNow()));
        return staff;
    }

    private static Task<HttpResponseMessage> CreateAsync(HttpClient admin, string name, string market = "US") =>
        admin.PostAsJsonAsync(Mine, new { name, market }, Ct);

    private static async Task<JsonElement> CreatedAsync(HttpClient admin, string market = "US")
    {
        using var created = await CreateAsync(admin, "Corner Bistro", market);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        return await BodyAsync(created);
    }

    private static async Task<string> CodeAsync(HttpClient admin)
    {
        var url = (await BodyAsync(await admin.PostAsync($"{Mine}/link", null, Ct))).GetProperty("url").GetString()!;
        url.ShouldMatch(@"^https://demo-\d\d\.demo\.localhost/visit#code=[\w-]+$");
        return url[(url.IndexOf('=', StringComparison.Ordinal) + 1)..];
    }

    /// <summary>The creator's browser on the restaurant's host, after its link was opened there.</summary>
    private async Task<HttpClient> EnterAsync(HttpClient admin, string host = "demo-01.demo.localhost")
    {
        var cookies = new CookieContainer();
        var browser = Keep(SignInRows.Browser(_api, host, cookies));
        using var request = VisitRequest(await CodeAsync(admin));
        (await browser.SendAsync(request, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        return browser;
    }

    private async Task<HttpClient> OwnerAsync(string market = "US")
    {
        var admin = await VisitorAsync();
        await CreatedAsync(admin, market);
        var browser = await EnterAsync(admin);
        (await browser.PostAsync("/api/auth/demo/owner", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        return browser;
    }

    private async Task<HttpResponseMessage> ExchangeAsync(string host, string code) =>
        await Keep(SignInRows.Browser(_api, host)).SendAsync(VisitRequest(code), Ct);

    private static HttpRequestMessage VisitRequest(string code)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Visit);
        request.Headers.Add("X-Visit-Code", code);
        request.Headers.Add("Sec-Fetch-Site", "same-origin");
        request.Options.Set(BrowserAppHandler.AsIs, true);
        return request;
    }

    /// <summary>What a bare request gets, without the parts that differ on every answer.</summary>
    private async Task<(HttpStatusCode Status, string Body, string Headers)> SendAsync(string host, string method, string path, string? cookie)
    {
        using var client = _api.CreateDefaultClient(new Uri($"https://{host}"));
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", cookie);
        }

        using var response = await client.SendAsync(request, Ct);
        var body = System.Text.RegularExpressions.Regex.Replace(await response.Content.ReadAsStringAsync(Ct), "\"traceId\":\"[^\"]*\"", "");
        return (response.StatusCode, body, string.Join(",", response.Headers.Concat(response.Content.Headers).Select(header => header.Key).Order(StringComparer.Ordinal)));
    }

    private static async Task<HttpResponseMessage> PlaceAsync(HttpClient guest, string path, object order)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{path}/orders") { Content = JsonContent.Create(order) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await guest.SendAsync(request, Ct);
    }

    private static async Task<List<string?>> SlugsAsync(HttpClient admin) =>
        [.. (await BodyAsync(await admin.GetAsync(Tenants, Ct))).GetProperty("tenants").EnumerateArray().Select(row => row.GetProperty("slug").GetString())];

    private async Task FillPlacesAsync(int count)
    {
        for (var place = 1; place <= count; place++)
        {
            var slug = $"demo-{place:00}";
            var id = await TenantRows.AddPlacedTenantAsync(sql, slug);
            await ExecuteAsync($"UPDATE platform.DemoSlot SET TenantId = '{id}', ClaimedAtUtc = SYSUTCDATETIME() WHERE Slug = '{slug}'");
        }
    }

    private static async Task ShouldBeProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await response.Content.ReadAsStringAsync(Ct);
        response.StatusCode.ShouldBe(status, body);
        JsonDocument.Parse(body).RootElement.GetProperty("code").GetString().ShouldBe(code);
    }

    private static async Task ShouldBeFieldAsync(HttpResponseMessage response, string field)
    {
        var body = await response.Content.ReadAsStringAsync(Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, $"{response.RequestMessage!.RequestUri} {body}");
        JsonDocument.Parse(body).RootElement.TryGetProperty("errors", out var errors).ShouldBeTrue($"{response.RequestMessage!.RequestUri} {body}");
        errors.TryGetProperty(field, out _).ShouldBeTrue($"{response.RequestMessage!.RequestUri} {body}");
    }

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync(Ct);
        response.IsSuccessStatusCode.ShouldBeTrue($"{response.RequestMessage!.RequestUri} {(int)response.StatusCode} {body}");
        return JsonDocument.Parse(body).RootElement;
    }

    private HttpClient Keep(HttpClient browser)
    {
        _open.Add(browser);
        return browser;
    }

    private async Task ExecuteAsync(string statement)
    {
        await using var connection = await sql.OpenAsync();
#pragma warning disable CA2100 // The statements are the tests' own.
        await using var command = new SqlCommand(statement, connection);
#pragma warning restore CA2100
        await command.ExecuteNonQueryAsync(Ct);
    }

    private async Task<int> CountAsync(string query) => (int)(await ScalarAsync(query))!;

    private async Task<Guid> IdAsync(string query) => (Guid)(await ScalarAsync(query))!;

    private async Task<object?> ScalarAsync(string query)
    {
        await using var connection = await sql.OpenAsync();
#pragma warning disable CA2100 // The queries are the tests' own.
        await using var command = new SqlCommand(query, connection);
#pragma warning restore CA2100
        return await command.ExecuteScalarAsync(Ct);
    }
}
