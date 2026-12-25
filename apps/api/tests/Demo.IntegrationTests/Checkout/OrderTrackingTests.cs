using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Demo.Data;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Audit;
using Demo.Platform.Email;
using Demo.Platform.Identity;
using Demo.Platform.Ordering;
using Demo.Platform.Taxes;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Checkout;

/// <summary>Following an order by its private link, and the email that carries one (D10.3 (5)).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed partial class OrderTrackingTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly string _host = $"f-{Guid.NewGuid():N}.demo.localhost";
    private Guid _tenant;
    private Guid _burger;
    private HttpClient _visitor = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "tracking");
        await TenantRows.AddHostAsync(sql, _tenant, _host);
        await TenantRows.ProvisionMenuAsync(sql, _tenant);
        _burger = await InTenantAsync(OrderableStore.AddAsync);
        _visitor = SignInRows.Browser(sql.Api, _host);
    }

    public ValueTask DisposeAsync()
    {
        _visitor.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task The_token_opens_the_order_without_the_customers_details()
    {
        var placed = await PlaceAsync(_visitor);

        using var response = await TrackAsync(_visitor, placed.Token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        var text = await response.Content.ReadAsStringAsync(Ct);
        var order = JsonDocument.Parse(text).RootElement;
        (order.GetProperty("number").GetInt32(), order.GetProperty("status").GetString(), order.GetProperty("type").GetString())
            .ShouldBe((1, "awaitingPayment", "pickup"));
        (order.GetProperty("store").GetProperty("name").GetString(), order.GetProperty("store").GetProperty("slug").GetString()).ShouldBe(("Austin", "austin"));
        order.GetProperty("total").GetProperty("amount").GetInt64().ShouldBe(1678);
        order.GetProperty("lines")[0].GetProperty("name").GetString().ShouldBe("Burger");
        order.GetProperty("steps").EnumerateArray().Select(step => step.GetProperty("status").GetString()).ShouldBe(["awaitingPayment"]);
        foreach (var secret in new[] { "Ana", "ana@example.test", "555-0101", "No onions", placed.Token })
        {
            text.ShouldNotContain(secret);
        }
    }

    [Fact]
    public async Task A_combo_is_kept_with_its_parts_and_shows_the_price_of_the_whole()
    {
        var meal = await InTenantAsync(OrderableStore.AddMealAsync);
        using var quoted = await _visitor.PostAsJsonAsync("/api/storefront/austin/quote", new { orderType = "pickup", lines = new[] { meal.Line(2) } }, Ct);
        var quote = (await quoted.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("lines")[0];

        var placed = await PlaceAsync(_visitor, lines: [meal.Line(2)], total: 3248);

        (Minor(quote, "unitPrice"), Minor(quote, "total"), quote.GetProperty("options").GetArrayLength()).ShouldBe((1500, 3000, 0));
        var parts = quote.GetProperty("parts");
        parts.EnumerateArray().Select(part => (part.GetProperty("optionId").GetGuid(), part.GetProperty("menuItemId").GetGuid(), part.GetProperty("name").GetString(), Minor(part, "price")))
            .ShouldBe([(meal.Burger, _burger, "Burger", 0), (meal.Cola, meal.ColaId, "Cola", 0)]);
        parts[0].GetProperty("options")[0].GetProperty("name").GetString().ShouldBe("No pickles");
        var lines = await InTenantAsync(db => db.Set<OrderLine>().Include(line => line.Options).Include(line => line.Taxes).OrderBy(line => line.SortOrder).ToListAsync(Ct));
        lines.Select(line => (line.Kind, line.Name, line.Quantity, line.UnitPriceMinor, line.TotalMinor)).ShouldBe([
            (OrderLineKind.Combo, "Burger meal", 2, 0, 0),
            (OrderLineKind.ComboPart, "Burger", 2, 1257, 2514),
            (OrderLineKind.ComboPart, "Cola", 2, 243, 486),
        ]);
        lines.Select(line => line.ParentLineId).ShouldBe([null, lines[0].Id, lines[0].Id]);
        lines[1].Options.ShouldHaveSingleItem().Name.ShouldBe("No pickles");
        lines.Sum(line => line.Taxes.Sum(share => share.TaxMinor)).ShouldBe(248);
        using var response = await TrackAsync(_visitor, placed.Token);
        (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("lines").EnumerateArray()
            .Select(line => (line.GetProperty("name").GetString(), Minor(line, "total")))
            .ShouldBe([("Burger meal", 3000), ("Burger", 2514), ("Cola", 486)]);
    }

    [Fact]
    public async Task A_wrong_or_missing_token_or_one_of_another_restaurant_finds_nothing()
    {
        var placed = await PlaceAsync(_visitor);
        var other = await TenantRows.AddPlacedTenantAsync(sql, "tracking-other");
        await TenantRows.AddHostAsync(sql, other, "x" + _host);
        using var elsewhere = SignInRows.Browser(sql.Api, "x" + _host);

        foreach (var (browser, token) in new (HttpClient, string?)[]
            { (_visitor, placed.Token[..^1]), (_visitor, ""), (_visitor, null), (_visitor, new string('a', 5_000)), (elsewhere, placed.Token) })
        {
            using var response = await TrackAsync(browser, token);
            await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.NotFound, "request.not_found");
        }
    }

    [Fact]
    public async Task The_order_can_be_followed_after_its_store_is_renamed_and_archived()
    {
        var placed = await PlaceAsync(_visitor);
        await InTenantAsync(async db =>
        {
            var store = await db.Stores.AsTracking().SingleAsync(row => row.Slug == OrderableStore.Slug, Ct);
            (store.Slug, store.ArchivedAtUtc) = ("congress", DateTime.UtcNow);
            return await db.SaveChangesAsync(Ct);
        });

        using var response = await TrackAsync(_visitor, placed.Token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("store").GetProperty("slug").ValueKind.ShouldBe(JsonValueKind.Null, "it has no menu to go to");
    }

    [Fact]
    public async Task Paying_sends_one_email_whose_link_opens_the_order_and_whose_token_is_not_in_the_audit_log()
    {
        var placed = await PlaceAsync(_visitor);
        (await EmailsAsync()).ShouldBeEmpty("nothing is confirmed before it is paid");

        await PayAsync(_visitor, placed.Secret);
        await PayAsync(_visitor, placed.Secret);

        var email = (await EmailsAsync()).ShouldHaveSingleItem();
        email.To.ShouldBe("ana@example.test");
        email.Subject.ShouldBe("Order 1 is confirmed");
        email.TextBody.ShouldContain("Order 1 at Austin");
        email.TextBody.ShouldContain("1 x Burger");
        email.TextBody.ShouldContain("16.78 USD");
        var link = Link().Match(email.TextBody);
        link.Success.ShouldBeTrue(email.TextBody);
        link.Groups["host"].Value.ShouldBe(_host);
        var token = link.Groups["token"].Value;
        token.ShouldNotBe(placed.Token, "only the hash of the browser's token is kept");
        foreach (var sent in new[] { token, placed.Token })
        {
            using var response = await TrackAsync(_visitor, sent);
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("status").GetString().ShouldBe("paid");
        }

        var order = await InTenantAsync(db => db.Orders.SingleAsync(Ct));
        order.TrackingTokenHash.ShouldBe(AccountTokens.Hash(placed.Token));
        order.EmailTokenHash.ShouldBe(AccountTokens.Hash(token));
        var audit = JsonSerializer.Serialize(await InTenantAsync(db => db.AuditLog.Select(entry => entry.Changes).ToListAsync(Ct)));
        audit.ShouldNotContain(token);
        audit.ShouldNotContain(Convert.ToBase64String(order.EmailTokenHash!));
    }

    [Fact]
    public async Task No_store_name_stops_an_order_from_being_paid()
    {
        var placed = await PlaceAsync(_visitor);
        await InTenantAsync(async db =>
        {
            var store = await db.Stores.AsTracking().SingleAsync(row => row.Slug == OrderableStore.Slug, Ct);
            store.Name = "Two\r\nlines " + new string('x', 180);
            return await db.SaveChangesAsync(Ct);
        });

        await PayAsync(_visitor, placed.Secret);

        (await InTenantAsync(db => db.Orders.SingleAsync(Ct))).Status.ShouldBe(OrderStatus.Paid);
        (await EmailsAsync()).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task The_email_of_a_delivery_lists_the_food_and_not_the_fee_or_the_address()
    {
        var placed = await PlaceAsync(_visitor, address: new { line1 = "1 Main St", city = "Austin", region = "TX", postalCode = "78701" });

        await PayAsync(_visitor, placed.Secret);

        var body = (await EmailsAsync()).ShouldHaveSingleItem().TextBody;
        body.Split('\n').Where(line => line.Contains(" x ", StringComparison.Ordinal)).ShouldBe(["1 x Burger: 15.50"]);
        body.ShouldNotContain("1 Main St");
        // The letters can be in the link's random token.
        Link().Replace(body, "").ShouldNotContain("Ana");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task In_a_demo_the_email_stays_in_the_app_whatever_the_address(bool demo)
    {
        await using var api = sql.Api.WithWebHostBuilder(builder => builder.UseSetting("Demo:Enabled", demo ? "true" : "false"));
        using var visitor = SignInRows.Browser(api, _host);
        var placed = await PlaceAsync(visitor, "someone@example.com");

        await PayAsync(visitor, placed.Secret);

        (await EmailsAsync()).ShouldHaveSingleItem().Demo.ShouldBe(demo);
    }

    [Fact]
    public async Task An_order_without_its_hashes_is_not_found_with_either_token()
    {
        var placed = await PlaceAsync(_visitor);
        await PayAsync(_visitor, placed.Secret);
        var token = Link().Match((await EmailsAsync()).Single().TextBody).Groups["token"].Value;
        await InTenantAsync(async db =>
        {
            var order = await db.Orders.AsTracking().SingleAsync(Ct);
            (order.TrackingTokenHash, order.EmailTokenHash) = (null, null);
            return await db.SaveChangesAsync(Ct);
        });

        foreach (var sent in new[] { token, placed.Token })
        {
            using var response = await TrackAsync(_visitor, sent);
            response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        }
    }

    [Fact]
    public async Task Every_step_the_order_took_is_shown_in_turn()
    {
        var placed = await PlaceAsync(_visitor);
        await PayAsync(_visitor, placed.Secret);
        await InTenantAsync(async db =>
        {
            var order = await db.Orders.AsTracking().SingleAsync(Ct);
            order.MoveTo(OrderStatus.Preparing, DateTime.UtcNow, ActorType.System, null);
            return await db.SaveChangesAsync(Ct);
        });

        using var response = await TrackAsync(_visitor, placed.Token);

        var order = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        order.GetProperty("status").GetString().ShouldBe("preparing");
        order.GetProperty("steps").EnumerateArray().Select(step => step.GetProperty("status").GetString())
            .ShouldBe(["awaitingPayment", "paid", "preparing"]);
    }

    [Fact]
    public async Task A_paid_orders_receipt_keeps_the_text_it_was_sold_with_and_skips_taxes_at_zero()
    {
        await ChangeProfileAsync("Tax invoice", "ABN", "12 345 678 901");
        await InTenantAsync(async db =>
        {
            var store = await db.Stores.Select(row => row.Id).SingleAsync(Ct);
            db.TaxComponents.Add(new TaxComponent
            {
                StoreId = store,
                Code = "CANS",
                Name = "Can tax",
                Rate = 0.03m,
                AppliesTo = [TaxCategoryKind.SoftDrink],
                EffectiveFrom = new(2020, 1, 1),
                SortOrder = 5,
            });
            return await db.SaveChangesAsync(Ct);
        });
        var placed = await PlaceAsync(_visitor);
        using var before = await TrackAsync(_visitor, placed.Token);
        await PayAsync(_visitor, placed.Secret);
        await ChangeProfileAsync("Docket", "ABN", "99 999 999 999");

        using var response = await TrackAsync(_visitor, placed.Token);

        (await before.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("receipt").ValueKind.ShouldBe(JsonValueKind.Null, "it isn't paid");
        var order = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var receipt = order.GetProperty("receipt");
        (receipt.GetProperty("title").GetString(), receipt.GetProperty("taxIdLabel").GetString(), receipt.GetProperty("taxId").GetString())
            .ShouldBe(("Tax invoice", "ABN", "12 345 678 901"));
        order.GetProperty("taxes").EnumerateArray().Select(tax => tax.GetProperty("name").GetString()).ShouldBe(["Texas sales tax"]);
    }

    private Task<int> ChangeProfileAsync(string title, string label, string number) => InTenantAsync(async db =>
    {
        var profile = await db.TaxProfiles.AsTracking().SingleAsync(Ct);
        (profile.ReceiptTitle, profile.TaxIdLabel, profile.TaxId) = (title, label, number);
        return await db.SaveChangesAsync(Ct);
    });

    [GeneratedRegex(@"https://(?<host>[^/\s]+)/orders#token=(?<token>[\w-]{43})\b")]
    private static partial Regex Link();

    private static Task<HttpResponseMessage> TrackAsync(HttpClient browser, string? token) =>
        browser.PostAsJsonAsync("/api/storefront/orders/tracking", new { token }, Ct);

    private static long Minor(JsonElement element, string name) => element.GetProperty(name).GetProperty("amount").GetInt64();

    private async Task<(string Token, string Secret)> PlaceAsync(
        HttpClient browser, string email = "ana@example.test", object? address = null, object[]? lines = null, long? total = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/storefront/austin/orders")
        {
            Content = JsonContent.Create(new
            {
                cart = new { orderType = address is null ? "pickup" : "delivery", lines = lines ?? [new { menuItemId = _burger, optionIds = Array.Empty<Guid>(), quantity = 1 }] },
                total = new { amount = total ?? (address is null ? 1678 : 2218), currency = "USD" },
                contact = new { name = "Ana Reyes", email, phone = "(312) 555-0101" },
                instructions = "No onions",
                address,
            }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        using var response = await browser.SendAsync(request, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        var placed = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        return (placed.GetProperty("token").GetString()!, placed.GetProperty("payment").GetProperty("clientSecret").GetString()!);
    }

    private static async Task PayAsync(HttpClient browser, string clientSecret)
    {
        using var response = await browser.PostAsJsonAsync("/api/storefront/austin/test-payments", new { clientSecret, approve = true }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
    }

    private Task<List<OutgoingEmail>> EmailsAsync() => InTenantAsync(db => db.OutgoingEmails.ToListAsync(Ct));

    private async Task<T> InTenantAsync<T>(Func<DemoDbContext, Task<T>> work)
    {
        await using var services = sql.CreateServices(TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);
        return await work(scope.ServiceProvider.GetRequiredService<DemoDbContext>());
    }
}
