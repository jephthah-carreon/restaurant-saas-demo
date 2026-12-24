using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Data;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Access;
using Demo.Platform.Errors;
using Demo.Platform.Ordering;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Ordering;

/// <summary>A restaurant's promo codes in the back office (D1.10).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class PromoCodeTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Path = "/api/backoffice/promo-codes";

    private readonly string _host = $"p-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private Guid _tenant;
    private HttpClient _owner = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "promo-codes");
        await TenantRows.AddHostAsync(sql, _tenant, _host);
        await TenantRows.AddStoreAsync(sql, _tenant, "chicago");
        await TenantRows.AddStoreAsync(sql, _tenant, "austin");
        await TenantRows.ProvisionMenuAsync(sql, _tenant);
        await InTenantAsync(async db =>
        {
            var food = await db.TaxCategories.Select(category => category.Id).FirstAsync(Ct);
            db.MenuItems.Add(new() { Name = "Burger", BasePrice = 15, TaxCategoryId = food });
            var side = db.ModifierGroups.Add(new() { Name = "Side" }).Entity;
            db.ModifierOptions.Add(new() { ModifierGroupId = side.Id, Name = "Onion rings" });
            return await db.SaveChangesAsync(Ct);
        });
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
    public async Task A_code_is_added_with_everything_it_asks_for()
    {
        using var response = await _owner.PostAsJsonAsync(Path, new
        {
            code = " take-5 ",
            amountOff = Usd(500),
            minimumOrder = Usd(3000),
            startsOn = "2026-12-24",
            endsOn = "2027-01-31",
            maxUses = 100,
        }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        var added = await BodyAsync(response);
        response.Headers.ETag!.ToString().ShouldBe(Etag(added));
        var list = await ListAsync();
        list.GetProperty("currency").GetString().ShouldBe("USD");
        list.GetProperty("canChange").GetBoolean().ShouldBeTrue();
        var code = list.GetProperty("promoCodes")[0];
        code.GetRawText().ShouldBe(added.GetRawText());
        (Code(code), Minor(code, "amountOff"), Minor(code, "minimumOrder")).ShouldBe(("TAKE-5", 500, 3000));
        code.GetProperty("percent").ValueKind.ShouldBe(JsonValueKind.Null);
        (code.GetProperty("startsOn").GetString(), code.GetProperty("endsOn").GetString()).ShouldBe(("2026-12-24", "2027-01-31"));
        (code.GetProperty("maxUses").GetInt32(), code.GetProperty("used").GetInt32(), code.GetProperty("canChange").GetBoolean()).ShouldBe((100, 0, true));
    }

    [Fact]
    public async Task A_code_changes_from_an_amount_to_a_percent_and_loses_its_limits()
    {
        var code = await AddAsync(new { code = "SPRING", amountOff = Usd(500), minimumOrder = Usd(3000), startsOn = "2026-12-24", endsOn = "2026-12-24", maxUses = 1 });

        using var response = await SendAsync(HttpMethod.Put, code, new { code = "SUMMER", percent = 15 });

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var changed = await BodyAsync(response);
        Etag(changed).ShouldNotBe(Etag(code));
        var row = await InTenantAsync(db => db.PromoCodes.SingleAsync(Ct));
        (row.Code, row.Percent, row.AmountMinor, row.MinimumMinor, row.StartsOn, row.EndsOn, row.MaxUses).ShouldBe(("SUMMER", 15, null, null, null, null, null));
        (await InTenantAsync(db => db.AuditLog.CountAsync(entry => entry.EntityType == nameof(PromoCode), Ct))).ShouldBe(2);
    }

    [Theory]
    [InlineData("""{ "code": "A B", "percent": 10 }""", "Code")]
    [InlineData("""{ "code": "TAKEN", "percent": 10 }""", "Code")]
    [InlineData("""{ "percent": 10 }""", "Code")]
    [InlineData("""{ "code": "SPRING" }""", "Percent")]
    [InlineData("""{ "code": "SPRING", "percent": 10, "amountOff": { "amount": 100, "currency": "USD" } }""", "Percent")]
    [InlineData("""{ "code": "SPRING", "percent": 0 }""", "Percent")]
    [InlineData("""{ "code": "SPRING", "percent": 100 }""", "Percent")]
    [InlineData("""{ "code": "SPRING", "amountOff": { "amount": 0, "currency": "USD" } }""", "AmountOff")]
    [InlineData("""{ "code": "SPRING", "amountOff": { "amount": 75001, "currency": "USD" } }""", "AmountOff")]
    [InlineData("""{ "code": "SPRING", "amountOff": { "amount": 100, "currency": "AUD" } }""", "AmountOff")]
    [InlineData("""{ "code": "SPRING", "percent": 10, "minimumOrder": { "amount": 0, "currency": "USD" } }""", "MinimumOrder")]
    [InlineData("""{ "code": "SPRING", "percent": 10, "minimumOrder": { "amount": 100, "currency": "AUD" } }""", "MinimumOrder")]
    [InlineData("""{ "code": "SPRING", "percent": 10, "startsOn": "2027-01-02", "endsOn": "2027-01-01" }""", "EndsOn")]
    [InlineData("""{ "code": "SPRING", "percent": 10, "maxUses": 0 }""", "MaxUses")]
    [InlineData("""{ "code": "SPRING", "percent": 10, "maxUses": 100001 }""", "MaxUses")]
    public async Task What_is_wrong_is_named_by_field(string body, string field)
    {
        await AddAsync(new { code = "taken", percent = 5 });
        var other = await AddAsync(new { code = "OTHER", percent = 5 });
        var request = JsonSerializer.Deserialize<JsonElement>(body);

        using var added = await _owner.PostAsJsonAsync(Path, request, Ct);
        using var changed = await SendAsync(HttpMethod.Put, other, request);

        foreach (var response in new[] { added, changed })
        {
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync(Ct));
            (await BodyAsync(response)).GetProperty("errors").EnumerateObject().Select(error => error.Name).ShouldBe([field]);
        }
    }

    [Fact]
    public async Task An_archived_code_is_gone_and_can_be_made_again()
    {
        var code = await AddAsync(new { code = "SPRING", percent = 10 });

        using var archived = await SendAsync(HttpMethod.Delete, code);

        archived.StatusCode.ShouldBe(HttpStatusCode.NoContent, await archived.Content.ReadAsStringAsync(Ct));
        (await ListAsync()).GetProperty("promoCodes").GetArrayLength().ShouldBe(0);
        using var again = await SendAsync(HttpMethod.Delete, code);
        await ShouldBeProblemAsync(again, HttpStatusCode.NotFound, ErrorCatalogue.NotFound);
        await AddAsync(new { code = "SPRING", percent = 20 });
    }

    [Fact]
    public async Task Changes_need_the_version_that_was_read()
    {
        var code = await AddAsync(new { code = "SPRING", percent = 10 });
        (await SendAsync(HttpMethod.Put, code, new { code = "SPRING", percent = 20 })).Dispose();

        foreach (var method in new[] { HttpMethod.Put, HttpMethod.Delete })
        {
            var body = method == HttpMethod.Put ? new { code = "SPRING", percent = 30 } : null;
            using var stale = await SendAsync(method, code, body);
            using var missing = await SendAsync(method, code, body, withEtag: false);
            await ShouldBeProblemAsync(stale, HttpStatusCode.PreconditionFailed, ErrorCatalogue.PreconditionFailed);
            await ShouldBeProblemAsync(missing, HttpStatusCode.PreconditionRequired, ErrorCatalogue.PreconditionRequired);
        }

        (await ListAsync()).GetProperty("promoCodes")[0].GetProperty("percent").GetInt32().ShouldBe(20);
    }

    [Fact]
    public async Task A_restaurant_has_room_for_20_codes()
    {
        await InTenantAsync(db =>
        {
            db.PromoCodes.AddRange(Enumerable.Range(1, PromoCode.MaxPerTenant).Select(number => new PromoCode { Code = $"CODE-{number}", Percent = 10, Currency = "USD" }));
            return db.SaveChangesAsync(Ct);
        });

        using var refused = await _owner.PostAsJsonAsync(Path, new { code = "SPRING", percent = 10 }, Ct);

        await ShouldBeProblemAsync(refused, HttpStatusCode.Conflict, ErrorCatalogue.Conflict);
    }

    [Fact]
    public async Task A_member_of_one_store_sees_every_use_and_changes_nothing()
    {
        var code = await AddAsync(new { code = "SPRING", percent = 10 });
        await UseAsync("chicago", 1);
        await UseAsync("austin", 1);
        await UseAsync("austin", 2, cancelled: true);
        var email = SignInRows.NewEmail("member");
        var membership = await SignInRows.AddMemberWithRoleAsync(
            sql, _tenant, await SignInRows.AddAccountAsync(sql, email, _password), null, [Permissions.Discounts.Manage]);
        await InviteRows.LimitToFirstStoreAsync(sql, _tenant, membership);
        using var member = await SignedInAsync(email);

        var list = await ListAsync(member);
        using var added = await member.PostAsJsonAsync(Path, new { code = "SUMMER", percent = 10 }, Ct);
        using var changed = await SendAsync(HttpMethod.Put, code, new { code = "SUMMER", percent = 10 }, browser: member);
        using var archived = await SendAsync(HttpMethod.Delete, code, browser: member);

        list.GetProperty("promoCodes")[0].GetProperty("used").GetInt32().ShouldBe(2);
        list.GetProperty("canChange").GetBoolean().ShouldBeFalse();
        list.GetProperty("readOnlyReason").GetString()!.ShouldContain("every store");
        foreach (var refused in new[] { added, changed, archived })
        {
            await ShouldBeProblemAsync(refused, HttpStatusCode.Forbidden, ErrorCatalogue.AllStoresRequired);
        }
    }

    [Fact]
    public async Task Codes_need_the_permission_even_to_look()
    {
        var email = SignInRows.NewEmail("member");
        await SignInRows.AddMemberWithRoleAsync(sql, _tenant, await SignInRows.AddAccountAsync(sql, email, _password), null, [Permissions.Orders.Read]);
        using var member = await SignedInAsync(email);

        using var refused = await member.GetAsync(Path, Ct);

        await ShouldBeProblemAsync(refused, HttpStatusCode.Forbidden, ErrorCatalogue.PermissionDenied);
    }

    [Fact]
    public async Task A_shared_demo_restaurant_keeps_its_own_codes_and_takes_clean_new_ones()
    {
        await InTenantAsync(db =>
        {
            db.PromoCodes.Add(new() { Code = "WELCOME10", Percent = 10, Currency = "USD" });
            return db.SaveChangesAsync(Ct);
        });
        await TenantRows.MarkSeededAsync(sql, _tenant);
        var own = (await ListAsync()).GetProperty("promoCodes")[0];

        using var changed = await SendAsync(HttpMethod.Put, own, new { code = "WELCOME10", percent = 90 });
        using var archived = await SendAsync(HttpMethod.Delete, own);
        using var rude = await _owner.PostAsJsonAsync(Path, new { code = "FUCK10", percent = 10 }, Ct);
        using var phone = await _owner.PostAsJsonAsync(Path, new { code = "312-555-0101", percent = 10 }, Ct);
        var visitors = await AddAsync(new { code = "SUMMER", percent = 10 });
        using var renamed = await SendAsync(HttpMethod.Put, visitors, new { code = "FUCK-10", percent = 10 });
        using var visitorsArchived = await SendAsync(HttpMethod.Delete, visitors);

        own.GetProperty("canChange").GetBoolean().ShouldBeFalse();
        visitors.GetProperty("canChange").GetBoolean().ShouldBeTrue();
        await ShouldBeProblemAsync(changed, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked);
        await ShouldBeProblemAsync(archived, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked);
        foreach (var refused in new[] { rude, phone, renamed })
        {
            await ShouldBeProblemAsync(refused, HttpStatusCode.BadRequest, ErrorCatalogue.ValidationFailed);
        }

        visitorsArchived.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task A_plan_without_promo_codes_shows_them_and_changes_none()
    {
        var code = await AddAsync(new { code = "SPRING", percent = 10 });
        await using (var connection = await sql.OpenAsync(DbLogin.Migrator))
        {
            await using var command = connection.CreateCommand();
            command.CommandText = """UPDATE platform.Tenant SET DisabledFeatures = '["promo-codes"]' WHERE Id = @tenant""";
            command.Parameters.AddWithValue("@tenant", _tenant);
            (await command.ExecuteNonQueryAsync(Ct)).ShouldBe(1);
        }

        using var refused = await SendAsync(HttpMethod.Delete, code);
        var list = await ListAsync();

        await ShouldBeProblemAsync(refused, HttpStatusCode.Conflict, ErrorCatalogue.FeatureOff);
        list.GetProperty("promoCodes").GetArrayLength().ShouldBe(1);
        list.GetProperty("canChange").GetBoolean().ShouldBeFalse();
        list.GetProperty("readOnlyReason").GetString()!.ShouldContain("switched off");
    }

    private static object Usd(long amount) => new { amount, currency = "USD" };

    private static string? Code(JsonElement code) => code.GetProperty("code").GetString();

    private static string Etag(JsonElement code) => code.GetProperty("etag").GetString()!;

    private static long Minor(JsonElement code, string name) => code.GetProperty(name).GetProperty("amount").GetInt64();

    private static Task<JsonElement> BodyAsync(HttpResponseMessage response) => response.Content.ReadFromJsonAsync<JsonElement>(Ct);

    private static Task ShouldBeProblemAsync(HttpResponseMessage response, HttpStatusCode status, ErrorDefinition error) =>
        ProblemResponse.ShouldBeAsync(response, status, error.Code);

    private async Task<JsonElement> ListAsync(HttpClient? browser = null)
    {
        using var response = await (browser ?? _owner).GetAsync(Path, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await BodyAsync(response);
    }

    private async Task<JsonElement> AddAsync(object code)
    {
        using var response = await _owner.PostAsJsonAsync(Path, code, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await BodyAsync(response);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, JsonElement code, object? body = null, bool withEtag = true, HttpClient? browser = null)
    {
        using var request = new HttpRequestMessage(method, $"{Path}/{code.GetProperty("id").GetString()}") { Content = body is null ? null : JsonContent.Create(body) };
        if (withEtag)
        {
            request.Headers.TryAddWithoutValidation("If-Match", Etag(code));
        }

        return await (browser ?? _owner).SendAsync(request, Ct);
    }

    /// <summary>An order at the store with the only code there is.</summary>
    private Task<int> UseAsync(string store, int number, bool cancelled = false) => InTenantAsync(async db =>
    {
        var utc = DateTime.UtcNow;
        var storeId = await db.Stores.Where(row => row.Slug == store).Select(row => row.Id).SingleAsync(Ct);
        var order = StaffOrderTests.NewOrder(storeId, await StaffOrderTests.MenuAsync(db), number, utc);
        order.Discounts.Add(new()
        {
            Kind = OrderDiscountKind.PromoCode,
            Code = "SPRING",
            PromoCodeId = await db.PromoCodes.Select(row => row.Id).SingleAsync(Ct),
            AmountMinor = 0,
            CreatedAtUtc = utc,
        });
        if (cancelled)
        {
            order.CancelUnpaid(utc, Platform.Audit.ActorType.System);
        }

        db.Orders.Add(order);
        return await db.SaveChangesAsync(Ct);
    });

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
