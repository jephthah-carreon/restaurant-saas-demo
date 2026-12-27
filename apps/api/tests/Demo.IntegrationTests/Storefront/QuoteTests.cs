using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Data;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Menus;
using Demo.Platform.Ordering;
using Demo.Platform.Payments;
using Demo.Platform.Taxes;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Storefront;

/// <summary>The price of a cart, worked out from the store's own rows (D10.3).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class QuoteTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly string _host = $"q-{Guid.NewGuid():N}.demo.localhost";
    private Guid _tenant;
    private Guid _burger;
    private Guid _onionRings;
    private HttpClient _visitor = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "quote");
        await TenantRows.AddHostAsync(sql, _tenant, _host);
        await TenantRows.AddStoreAsync(sql, _tenant, "austin");
        await TenantRows.AddStoreAsync(sql, _tenant, "bare");
        await TenantRows.ProvisionMenuAsync(sql, _tenant);
        await InTenantAsync(AddMenuAsync);
        _visitor = SignInRows.Browser(sql.Api, _host);
    }

    public ValueTask DisposeAsync()
    {
        _visitor.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task A_cart_is_priced_with_the_stores_prices_fee_tip_and_tax()
    {
        var quote = await QuoteAsync(new
        {
            orderType = "delivery",
            lines = new[] { new { menuItemId = _burger, quantity = 2, optionIds = new[] { _onionRings } } },
            tip = new { percent = 20 },
        });

        var line = quote.GetProperty("lines")[0];
        line.GetProperty("name").GetString().ShouldBe("Burger");
        line.GetProperty("problem").ValueKind.ShouldBe(JsonValueKind.Null);
        line.GetProperty("options")[0].GetProperty("name").GetString().ShouldBe("Onion rings");
        (Minor(line, "unitPrice"), Minor(line, "total")).ShouldBe((1700, 3400));
        (Minor(quote, "subtotal"), Minor(quote, "deliveryFee"), Minor(quote, "tip"), Minor(quote, "tax"), Minor(quote, "total")).ShouldBe((3400, 499, 680, 322, 4901));
        quote.GetProperty("taxes").EnumerateArray().Select(tax => (tax.GetProperty("name").GetString(), Minor(tax, "amount"))).ShouldBe([("Texas sales tax", 322)]);
        quote.GetProperty("pricesIncludeTax").GetBoolean().ShouldBeFalse();
        quote.GetProperty("problems").GetArrayLength().ShouldBe(0);
        quote.GetProperty("canBePlaced").GetBoolean().ShouldBeTrue();
        quote.GetProperty("tipPercentages").EnumerateArray().Select(tip => tip.GetInt32()).ShouldBe([10, 15, 20]);
    }

    [Fact]
    public async Task A_promo_code_is_priced_however_it_is_typed()
    {
        (await QuoteAsync(Cart())).GetProperty("takesPromoCodes").GetBoolean().ShouldBeFalse("the restaurant has none");
        await AddCodeAsync(code => (code.Percent, code.MinimumMinor, code.StartsOn, code.EndsOn) = (10, 1550, Today(), Today()));

        var quote = await QuoteAsync(new
        {
            orderType = "delivery",
            lines = new[] { new { menuItemId = _burger, quantity = 1, optionIds = Array.Empty<Guid>() } },
            tip = new { percent = 20 },
            promoCode = " spring ",
        });

        quote.GetProperty("takesPromoCodes").GetBoolean().ShouldBeTrue();
        var promo = quote.GetProperty("promo");
        (promo.GetProperty("code").GetString(), Minor(promo, "discount"), Minor(promo, "minimum"), Problem(quote)).ShouldBe(("SPRING", 155, 1550, null));
        // 13.95 + 4.99 taxed at 8.25%, and a tip on 13.95.
        (Minor(quote, "subtotal"), Minor(quote, "tip"), Minor(quote, "tax"), Minor(quote, "total")).ShouldBe((1550, 279, 156, 2329));
        quote.GetProperty("canBePlaced").GetBoolean().ShouldBeTrue();
        (await QuoteAsync(Cart(" "))).GetProperty("promo").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Theory]
    [InlineData("other", "notFound")]
    [InlineData("shape", "notFound")]
    [InlineData("archived", "notFound")]
    [InlineData("off", "notFound")]
    [InlineData("tomorrow", "notStarted")]
    [InlineData("yesterday", "ended")]
    [InlineData("minimum", "belowMinimum")]
    public async Task A_code_that_cant_be_used_says_why(string scenario, string problem)
    {
        await AddCodeAsync(code =>
        {
            code.Percent = 10;
            code.ArchivedAtUtc = scenario == "archived" ? DateTime.UtcNow : null;
            code.StartsOn = scenario == "tomorrow" ? Today().AddDays(1) : null;
            code.EndsOn = scenario == "yesterday" ? Today().AddDays(-1) : null;
            code.MinimumMinor = scenario == "minimum" ? 1551 : null;
        });
        if (scenario == "off")
        {
            await using var connection = await sql.OpenAsync(DbLogin.Migrator);
            await using var command = connection.CreateCommand();
            command.CommandText = """UPDATE platform.Tenant SET DisabledFeatures = '["promo-codes"]' WHERE Id = @tenant""";
            command.Parameters.AddWithValue("@tenant", _tenant);
            (await command.ExecuteNonQueryAsync(Ct)).ShouldBe(1);
        }

        var quote = await QuoteAsync(Cart(scenario switch { "other" => "SUMMER", "shape" => "50% off", _ => "SPRING" }));

        Problem(quote).ShouldBe(problem);
        (Minor(quote.GetProperty("promo"), "discount"), Minor(quote, "total")).ShouldBe((0, 1678));
        quote.GetProperty("problems").EnumerateArray().Select(row => row.GetString()).ShouldBe(["promoCodeNotUsable"]);
        quote.GetProperty("takesPromoCodes").GetBoolean().ShouldBe(scenario is not ("off" or "archived"));
        quote.GetProperty("canBePlaced").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task A_plan_without_delivery_takes_no_delivery_order_whatever_the_store_says()
    {
        await TenantRows.DisableFeatureAsync(sql, _tenant, TenantFeatures.Delivery);

        var quote = await QuoteAsync(new { orderType = "delivery", lines = new[] { new { menuItemId = _burger, quantity = 1, optionIds = new[] { _onionRings } } } });

        quote.GetProperty("problems").EnumerateArray().Select(problem => problem.GetString()).ShouldContain("orderTypeOff");
        quote.GetProperty("canBePlaced").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task A_code_is_never_longer_than_one_can_be() =>
        (await ErrorFieldsAsync(Cart(new string('A', 41)))).ShouldBe(["PromoCode"]);

    [Fact]
    public async Task A_store_nobody_has_set_up_is_priced_from_the_defaults_and_is_closed()
    {
        var quote = await QuoteAsync(Cart(), "bare");

        quote.GetProperty("problems").EnumerateArray().Select(problem => problem.GetString()).ShouldBe(["storeClosed"]);
        (Minor(quote, "subtotal"), Minor(quote, "tax"), Minor(quote, "total")).ShouldBe((1450, 0, 1450));
        quote.GetProperty("deliveryFee").ValueKind.ShouldBe(JsonValueKind.Null);
        quote.GetProperty("tipPercentages").GetArrayLength().ShouldBe(0);
        quote.GetProperty("canBePlaced").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task What_cant_be_ordered_is_named()
    {
        await InTenantAsync(async db =>
        {
            db.StoreSoldOuts.Add(new StoreSoldOut { StoreId = await StoreAsync(db), MenuItemId = _burger });
            return await db.SaveChangesAsync(Ct);
        });

        var quote = await QuoteAsync(new
        {
            orderType = "dineIn",
            lines = new[] { new { menuItemId = _burger, quantity = 1, optionIds = Array.Empty<Guid>() }, new { menuItemId = Guid.NewGuid(), quantity = 1, optionIds = Array.Empty<Guid>() } },
        });

        quote.GetProperty("lines").EnumerateArray().Select(line => (line.GetProperty("name").GetString(), line.GetProperty("problem").GetString()))
            .ShouldBe([("Burger", "soldOut"), (null, "notOnMenu")]);
        quote.GetProperty("problems").EnumerateArray().Select(problem => problem.GetString()).ShouldBe(["orderTypeOff"]);
    }

    [Fact]
    public async Task A_new_tax_rate_counts_from_its_first_day()
    {
        await InTenantAsync(async db =>
        {
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("America/New_York")));
            var store = await StoreAsync(db);
            db.TaxComponents.AddRange(Rate(store, 0.10m, today), Rate(store, 0.50m, today.AddDays(1)));
            return await db.SaveChangesAsync(Ct);
        });

        Minor(await QuoteAsync(Cart()), "tax").ShouldBe(155);
    }

    [Fact]
    public async Task A_surcharge_follows_the_stores_own_date_on_the_menu_and_in_the_price()
    {
        // Somewhere the date isn't the server's.
        var now = DateTime.UtcNow;
        var (zone, hours) = now.Hour >= 12 ? ("Etc/GMT-14", 14) : ("Etc/GMT+12", -12);
        var today = DateOnly.FromDateTime(now.AddHours(hours));
        await InTenantAsync(async db =>
        {
            var store = await db.Stores.AsTracking().SingleAsync(row => row.Slug == "austin", Ct);
            store.TimeZone = zone;
            var settings = await db.StorePaymentSettings.AsTracking().SingleAsync(row => row.StoreId == store.Id, Ct);
            (settings.SurchargeName, settings.SurchargePercent, settings.SurchargeDates) = ("Holiday surcharge", 10, [today]);
            return await db.SaveChangesAsync(Ct);
        });

        var menu = await _visitor.GetFromJsonAsync<JsonElement>("/api/storefront/austin/menu", Ct);
        var quote = await QuoteAsync(Cart());

        menu.GetProperty("surcharge").GetProperty("name").GetString().ShouldBe("Holiday surcharge");
        menu.GetProperty("surcharge").GetProperty("percent").GetDecimal().ShouldBe(10);
        quote.GetProperty("surcharge").GetProperty("name").GetString().ShouldBe("Holiday surcharge (10%)");
        Minor(quote.GetProperty("surcharge"), "amount").ShouldBe(Minor(quote, "subtotal") / 10);

        await InTenantAsync(async db =>
        {
            var settings = await db.StorePaymentSettings.AsTracking().SingleAsync(row => row.SurchargeName != null, Ct);
            settings.SurchargeDates = [DateOnly.FromDateTime(now)];
            return await db.SaveChangesAsync(Ct);
        });

        (await _visitor.GetFromJsonAsync<JsonElement>("/api/storefront/austin/menu", Ct)).GetProperty("surcharge").ValueKind.ShouldBe(JsonValueKind.Null);
        (await QuoteAsync(Cart())).GetProperty("surcharge").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Wrong_carts_are_refused_by_field()
    {
        object Line(int quantity = 1, params Guid[] options) => new { menuItemId = _burger, quantity, optionIds = options };

        (await ErrorFieldsAsync(new { })).ShouldBe(["OrderType", "Lines"], ignoreOrder: true);
        (await ErrorFieldsAsync(new { orderType = "pickup", lines = Array.Empty<object>() })).ShouldBe(["Lines"]);
        (await ErrorFieldsAsync(new { orderType = "pickup", lines = Enumerable.Repeat(Line(), 21) })).ShouldBe(["Lines"]);
        (await ErrorFieldsAsync(new { orderType = "pickup", lines = new[] { Line(0), Line(51), Line(1, _onionRings, _onionRings), null, new { quantity = 1 } } }))
            .ShouldBe(["Lines[0].Quantity", "Lines[1].Quantity", "Lines[2].OptionIds", "Lines[3].MenuItemId", "Lines[4].MenuItemId"], ignoreOrder: true);
        (await ErrorFieldsAsync(new { orderType = "pickup", lines = new[] { Line(1, [.. Enumerable.Range(0, 101).Select(_ => Guid.NewGuid())]) } })).ShouldBe(["Lines[0].OptionIds"]);
        object Combo(params object?[] parts) => new { menuItemId = _burger, quantity = 1, parts };
        object Part(Guid? optionId, params Guid[] optionIds) => new { optionId, optionIds };
        (await ErrorFieldsAsync(new
        {
            orderType = "pickup",
            lines = new[]
            {
                Combo(Part(_burger, _onionRings)),
                Combo(Part(null)),
                Combo([null]),
                Combo(Part(_burger), Part(_burger)),
                Combo(Part(_burger, _onionRings, _onionRings)),
                Combo(Part(_burger, [.. Enumerable.Range(0, 60).Select(_ => Guid.NewGuid())]), Part(_onionRings, [.. Enumerable.Range(0, 41).Select(_ => Guid.NewGuid())])),
            },
        })).ShouldBe(["Lines[1].Parts", "Lines[2].Parts", "Lines[3].Parts", "Lines[4].Parts", "Lines[5].Parts"], ignoreOrder: true);
        (await ErrorFieldsAsync(new { orderType = "pickup", lines = new[] { Line() }, tip = new { percent = 10, amount = new { amount = 100, currency = "USD" } } })).ShouldBe(["Tip"]);
        (await ErrorFieldsAsync(new { orderType = "pickup", lines = new[] { Line() }, tip = new { amount = new { amount = 100, currency = "AUD" } } })).ShouldBe(["Tip.Amount"]);
        (await ErrorFieldsAsync(new { orderType = "pickup", lines = new[] { Line() }, tip = new { amount = new { amount = -1, currency = "USD" } } })).ShouldBe(["Tip.Amount"]);
        (await ErrorFieldsAsync(new { orderType = "pickup", lines = new[] { Line() }, tip = new { amount = new { amount = 10_001, currency = "USD" } } })).ShouldBe(["Tip.Amount"]);
    }

    [Fact]
    public async Task A_store_that_takes_no_orders_has_no_quote()
    {
        await InTenantAsync(async db =>
        {
            (await db.Stores.AsTracking().SingleAsync(store => store.Slug == "bare", Ct)).Status = StoreStatus.Inactive;
            return await db.SaveChangesAsync(Ct);
        });

        foreach (var slug in new[] { "bare", "nowhere" })
        {
            using var response = await _visitor.PostAsJsonAsync($"/api/storefront/{slug}/quote", Cart(), Ct);
            await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.NotFound, "request.not_found");
        }
    }

    private object Cart(string? promoCode = null) =>
        new { orderType = "pickup", lines = new[] { new { menuItemId = _burger, quantity = 1, optionIds = Array.Empty<Guid>() } }, promoCode };

    private static string? Problem(JsonElement quote) => quote.GetProperty("promo").GetProperty("problem").GetString();

    /// <summary>The date at the store, which is in New York.</summary>
    private static DateOnly Today() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("America/New_York")));

    private Task<int> AddCodeAsync(Action<PromoCode> change) => InTenantAsync(db =>
    {
        change(db.PromoCodes.Add(new() { Code = "SPRING", Currency = "USD" }).Entity);
        return db.SaveChangesAsync(Ct);
    });

    private static long Minor(JsonElement element, string name) => element.GetProperty(name).GetProperty("amount").GetInt64();

    private static TaxComponent Rate(Guid store, decimal rate, DateOnly from) => new()
    {
        StoreId = store,
        Code = "TX_SALES",
        Name = "Texas sales tax",
        Rate = rate,
        AppliesTo = [TaxCategoryKind.PreparedFood],
        EffectiveFrom = from,
    };

    private static Task<Guid> StoreAsync(DemoDbContext db) => db.Stores.Where(store => store.Slug == "austin").Select(store => store.Id).SingleAsync(Ct);

    private async Task<int> AddMenuAsync(DemoDbContext db)
    {
        var austin = await StoreAsync(db);
        var food = await db.TaxCategories.Where(category => category.Kind == TaxCategoryKind.PreparedFood).Select(category => category.Id).SingleAsync(Ct);
        var mains = db.Categories.Add(new Category { MenuId = await db.Menus.Select(menu => menu.Id).SingleAsync(Ct), Name = "Mains" }).Entity;
        var burger = db.MenuItems.Add(new MenuItem { Name = "Burger", BasePrice = 14.50m, TaxCategoryId = food }).Entity;
        db.CategoryItems.Add(new CategoryItem { CategoryId = mains.Id, MenuItemId = burger.Id });
        var side = db.ModifierGroups.Add(new ModifierGroup { Name = "Side", MaxSelections = 1 }).Entity;
        var rings = db.ModifierOptions.Add(new ModifierOption { ModifierGroupId = side.Id, Name = "Onion rings", PriceDelta = 1.50m }).Entity;
        db.MenuItemModifierGroups.Add(new MenuItemModifierGroup { MenuItemId = burger.Id, ModifierGroupId = side.Id });
        db.StoreMenuItems.Add(new StoreMenuItem { StoreId = austin, MenuItemId = burger.Id, Price = 15.50m });
        db.StoreOpeningPeriods.AddRange(Enum.GetValues<DayOfWeek>().Select(day =>
            new StoreOpeningPeriod { StoreId = austin, Day = day, OpensAt = new(0, 0), ClosesAt = new(0, 0) }));
        db.TaxProfiles.Add(TaxPresets.Austin.ProfileFor(austin));
        db.TaxComponents.AddRange(TaxPresets.Austin.ComponentsFor(austin));
        db.StorePaymentSettings.Add(new StorePaymentSettings { StoreId = austin, TipsEnabled = true, DeliveryFeeMinor = 499 });
        db.StoreOrderingSettings.Add(new StoreOrderingSettings { StoreId = austin, WebDelivery = true });
        (_burger, _onionRings) = (burger.Id, rings.Id);
        return await db.SaveChangesAsync(Ct);
    }

    private async Task<JsonElement> QuoteAsync(object cart, string store = "austin")
    {
        using var response = await _visitor.PostAsJsonAsync($"/api/storefront/{store}/quote", cart, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private async Task<List<string>> ErrorFieldsAsync(object cart)
    {
        using var response = await _visitor.PostAsJsonAsync("/api/storefront/austin/quote", cart, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync(Ct));
        return [.. (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("errors").EnumerateObject().Select(field => field.Name)];
    }

    private async Task<T> InTenantAsync<T>(Func<DemoDbContext, Task<T>> work)
    {
        await using var services = sql.CreateServices(TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);
        return await work(scope.ServiceProvider.GetRequiredService<DemoDbContext>());
    }
}
