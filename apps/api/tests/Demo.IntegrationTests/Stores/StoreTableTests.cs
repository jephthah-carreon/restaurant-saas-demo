using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Data;
using Demo.Features.Storefront;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.PlatformAuth;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Access;
using Demo.Platform.Errors;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Stores;

/// <summary>A store's tables and the signed links on their QR codes, in the back office (D10.3 (8)).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class StoreTableTests(SqlServerFixture sql) : IAsyncLifetime
{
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
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "store-tables");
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
    public async Task An_added_table_has_a_link_that_leads_back_to_it()
    {
        var table = await AddAsync(_austin, " Patio 1 ");

        Name(table).ShouldBe("Patio 1");
        var link = new Uri(Link(table));
        (link.Scheme, link.Host, link.AbsolutePath, link.Query).ShouldBe(("https", _host, "/table", ""));
        link.Fragment.ShouldStartWith("#t=");
        var row = await InTenantAsync(db => db.StoreTables.SingleAsync(Ct));
        row.StoreId.ShouldBe(_austin);
        sql.Api.Services.GetRequiredService<TableTokens>().IsFor(link.Fragment[3..], row).ShouldBeTrue();
        Link((await ListAsync(_austin)).GetProperty("tables")[0]).ShouldBe(Link(table), "it can be printed again");
        (await ListAsync(_chicago)).GetProperty("tables").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Tables_are_listed_as_people_count()
    {
        foreach (var name in new[] { "10", "Bar", "2", "1" })
        {
            await AddAsync(_austin, name);
        }

        (await ListAsync(_austin)).GetProperty("tables").EnumerateArray().Select(Name).ShouldBe(["1", "2", "10", "Bar"]);
    }

    [Fact]
    public async Task A_renamed_table_keeps_its_link()
    {
        var table = await AddAsync(_austin, "1");

        using var renamed = await SendAsync(HttpMethod.Put, _austin, Id(table), Etag(table), new { name = "Window" });

        renamed.StatusCode.ShouldBe(HttpStatusCode.OK, await renamed.Content.ReadAsStringAsync(Ct));
        var body = await BodyAsync(renamed);
        (Name(body), Link(body)).ShouldBe(("Window", Link(table)));
        renamed.Headers.ETag!.ToString().ShouldBe(Etag(body));
        Etag(body).ShouldNotBe(Etag(table));
    }

    [Fact]
    public async Task A_replaced_code_gives_a_new_link_and_ends_the_old_one()
    {
        var table = await AddAsync(_austin, "1");

        using var replaced = await SendAsync(HttpMethod.Post, _austin, Id(table) + "/replace-code", Etag(table));

        replaced.StatusCode.ShouldBe(HttpStatusCode.OK, await replaced.Content.ReadAsStringAsync(Ct));
        Link(await BodyAsync(replaced)).ShouldNotBe(Link(table));
        var row = await InTenantAsync(db => db.StoreTables.SingleAsync(Ct));
        sql.Api.Services.GetRequiredService<TableTokens>().IsFor(new Uri(Link(table)).Fragment[3..], row).ShouldBeFalse();
        (await AuditedAsync("table.code_replaced")).ShouldBe(1);
    }

    [Fact]
    public async Task An_archived_table_is_gone_and_its_name_is_free_again()
    {
        var table = await AddAsync(_austin, "1");

        using var archived = await SendAsync(HttpMethod.Delete, _austin, Id(table), Etag(table));

        archived.StatusCode.ShouldBe(HttpStatusCode.NoContent, await archived.Content.ReadAsStringAsync(Ct));
        (await ListAsync(_austin)).GetProperty("tables").GetArrayLength().ShouldBe(0);
        using var again = await SendAsync(HttpMethod.Delete, _austin, Id(table), Etag(table));
        await ShouldBeProblemAsync(again, HttpStatusCode.NotFound, ErrorCatalogue.NotFound);
        Link(await AddAsync(_austin, "1")).ShouldNotBe(Link(table));
    }

    [Fact]
    public async Task Wrong_and_taken_names_are_refused()
    {
        var table = await AddAsync(_austin, "Bar");
        var other = await AddAsync(_austin, "1");

        foreach (var name in new[] { null, " ", new string('x', 21), "a\nb", "bar" })
        {
            using var added = await PostAsync(_austin, name);
            using var renamed = await SendAsync(HttpMethod.Put, _austin, Id(other), Etag(other), new { name });
            (await ErrorFieldsAsync(added)).ShouldBe(["Name"], name);
            (await ErrorFieldsAsync(renamed)).ShouldBe(["Name"], name);
        }

        using var recased = await SendAsync(HttpMethod.Put, _austin, Id(table), Etag(table), new { name = "BAR" });
        recased.StatusCode.ShouldBe(HttpStatusCode.OK);
        await AddAsync(_chicago, "Bar");
    }

    [Theory]
    [InlineData("Straße", "Strasse")]
    [InlineData("Patio 🌿", "Patio 🌸")]
    public async Task Names_the_database_takes_for_the_same_are_refused_too(string first, string second)
    {
        await AddAsync(_austin, first);
        var other = await AddAsync(_austin, "1");

        using var added = await PostAsync(_austin, second);
        using var renamed = await SendAsync(HttpMethod.Put, _austin, Id(other), Etag(other), new { name = second });

        (await ErrorFieldsAsync(added)).ShouldBe(["Name"]);
        (await ErrorFieldsAsync(renamed)).ShouldBe(["Name"]);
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

        var looking = await ListAsync(_austin, support);
        using var allowed = await admin.PostAsJsonAsync($"/api/platform/support-sessions/{session}/allow-changes", new { reason = "The owner asked" }, Ct);
        using var added = await PostAsync(_austin, "1", support);

        looking.GetProperty("canChange").GetBoolean().ShouldBeFalse();
        looking.GetProperty("readOnlyReason").GetString().ShouldBe("This support session can only look.");
        added.StatusCode.ShouldBe(HttpStatusCode.Created, await added.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Changes_need_the_version_that_was_read()
    {
        var table = await AddAsync(_austin, "1");
        (await SendAsync(HttpMethod.Put, _austin, Id(table), Etag(table), new { name = "2" })).Dispose();

        foreach (var (method, path) in new[] { (HttpMethod.Put, ""), (HttpMethod.Post, "/replace-code"), (HttpMethod.Delete, "") })
        {
            using var stale = await SendAsync(method, _austin, Id(table) + path, Etag(table), method == HttpMethod.Put ? new { name = "3" } : null);
            using var missing = await SendAsync(method, _austin, Id(table) + path, null, method == HttpMethod.Put ? new { name = "3" } : null);
            await ShouldBeProblemAsync(stale, HttpStatusCode.PreconditionFailed, ErrorCatalogue.PreconditionFailed);
            await ShouldBeProblemAsync(missing, HttpStatusCode.PreconditionRequired, ErrorCatalogue.PreconditionRequired);
        }

        Name((await ListAsync(_austin)).GetProperty("tables")[0]).ShouldBe("2");
    }

    [Fact]
    public async Task A_store_has_room_for_so_many_tables()
    {
        await InTenantAsync(async db =>
        {
            db.StoreTables.AddRange(Enumerable.Range(1, StoreTable.MaxPerStore).Select(number => new StoreTable { StoreId = _austin, Name = $"T{number}" }));
            return await db.SaveChangesAsync(Ct);
        });

        using var refused = await PostAsync(_austin, "One more");

        await ShouldBeProblemAsync(refused, HttpStatusCode.Conflict, ErrorCatalogue.Conflict);
    }

    [Fact]
    public async Task A_shared_demo_restaurant_shows_its_tables_and_changes_none()
    {
        var table = await AddAsync(_austin, "1");
        await TenantRows.MarkSeededAsync(sql, _tenant);

        using var added = await PostAsync(_austin, "2");
        using var renamed = await SendAsync(HttpMethod.Put, _austin, Id(table), Etag(table), new { name = "3" });
        using var replaced = await SendAsync(HttpMethod.Post, _austin, Id(table) + "/replace-code", Etag(table));
        using var archived = await SendAsync(HttpMethod.Delete, _austin, Id(table), Etag(table));

        foreach (var refused in new[] { added, renamed, replaced, archived })
        {
            await ShouldBeProblemAsync(refused, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked);
        }

        var list = await ListAsync(_austin);
        list.GetProperty("canChange").GetBoolean().ShouldBeFalse();
        list.GetProperty("readOnlyReason").GetString()!.ShouldContain("shared demo restaurant");
        Link(list.GetProperty("tables")[0]).ShouldBe(Link(table));
    }

    [Fact]
    public async Task A_one_store_member_changes_only_their_own_stores_tables()
    {
        var (member, own, other) = await OneStoreMemberAsync(Permissions.Stores.Read, Permissions.Stores.TablesWrite);
        using var browser = member;
        var elsewhere = await AddAsync(other, "1");
        var mine = await AddAsync(own, "1");

        using var added = await PostAsync(own, "2", browser);
        using var refused = await PostAsync(other, "2", browser);
        using var crossed = await SendAsync(HttpMethod.Delete, own, Id(elsewhere), Etag(elsewhere), browser: browser);
        using var wrongStore = await SendAsync(HttpMethod.Delete, other, Id(mine), Etag(mine));

        added.StatusCode.ShouldBe(HttpStatusCode.Created);
        await ShouldBeProblemAsync(refused, HttpStatusCode.NotFound, ErrorCatalogue.NotFound);
        await ShouldBeProblemAsync(crossed, HttpStatusCode.NotFound, ErrorCatalogue.NotFound);
        await ShouldBeProblemAsync(wrongStore, HttpStatusCode.NotFound, ErrorCatalogue.NotFound);
    }

    [Fact]
    public async Task Someone_who_can_only_read_stores_sees_why_they_cannot_change_tables()
    {
        var (member, own, _) = await OneStoreMemberAsync(Permissions.Stores.Read);
        using var browser = member;

        var seen = await ListAsync(own, browser);
        using var refused = await PostAsync(own, "1", browser);

        seen.GetProperty("canChange").GetBoolean().ShouldBeFalse();
        seen.GetProperty("readOnlyReason").GetString().ShouldBe("Your role can't change tables.");
        await ShouldBeProblemAsync(refused, HttpStatusCode.Forbidden, ErrorCatalogue.PermissionDenied);
    }

    private static string Path(Guid store) => $"/api/backoffice/stores/{store}/tables";

    private static string? Name(JsonElement table) => table.GetProperty("name").GetString();

    private static string Id(JsonElement table) => table.GetProperty("id").GetString()!;

    private static string Link(JsonElement table) => table.GetProperty("link").GetString()!;

    private static string Etag(JsonElement table) => table.GetProperty("etag").GetString()!;

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response) => await response.Content.ReadFromJsonAsync<JsonElement>(Ct);

    private static async Task<List<string>> ErrorFieldsAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync(Ct));
        return [.. (await BodyAsync(response)).GetProperty("errors").EnumerateObject().Select(field => field.Name)];
    }

    private static Task ShouldBeProblemAsync(HttpResponseMessage response, HttpStatusCode status, ErrorDefinition error) =>
        ProblemResponse.ShouldBeAsync(response, status, error.Code);

    private Task<int> AuditedAsync(string action) => InTenantAsync(db => db.AuditLog.CountAsync(entry => entry.Action == action, Ct));

    private async Task<JsonElement> ListAsync(Guid store, HttpClient? browser = null)
    {
        using var response = await (browser ?? _owner).GetAsync(Path(store), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await BodyAsync(response);
    }

    private Task<HttpResponseMessage> PostAsync(Guid store, string? name, HttpClient? browser = null) =>
        (browser ?? _owner).PostAsJsonAsync(Path(store), new { name }, Ct);

    private async Task<JsonElement> AddAsync(Guid store, string name)
    {
        using var response = await PostAsync(store, name);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await BodyAsync(response);
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method, Guid store, string path, string? etag, object? body = null, HttpClient? browser = null)
    {
        using var request = new HttpRequestMessage(method, $"{Path(store)}/{path}") { Content = body is null ? null : JsonContent.Create(body) };
        if (etag is not null)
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
