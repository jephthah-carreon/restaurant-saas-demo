using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Data;
using Demo.Data.Audit;
using Demo.Data.Reporting;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Sql;
using Demo.Jobs;
using Demo.Platform.Audit;
using Demo.Platform.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.VisitorRestaurants;

/// <summary>A visitor's restaurant is cleared away after a day, or two hours without a visit (D21.1 (4)).</summary>
public sealed partial class VisitorRestaurantTests
{
    private const int PermissionDenied = 229;

    /// <summary>Every table that names a tenant, the place apart, with how many rows this tenant has there.</summary>
    private const string RowsPerTable = """
        DECLARE @sql nvarchar(max) = (
            SELECT STRING_AGG(CAST(CONCAT('SELECT ''', SCHEMA_NAME(t.schema_id), '.', t.name, ''' AS Name, COUNT(*) AS Rows FROM ',
                QUOTENAME(SCHEMA_NAME(t.schema_id)), '.', QUOTENAME(t.name), ' WHERE TenantId = @t') AS nvarchar(max)), ' UNION ALL ')
            FROM sys.tables AS t JOIN sys.columns AS c ON c.object_id = t.object_id AND c.name = 'TenantId');
        EXEC sp_executesql @sql, N'@t uniqueidentifier', @t;
        """;

    [Fact]
    public async Task Two_hours_without_a_visit_clear_it_and_a_visit_starts_them_again()
    {
        var admin = await VisitorAsync();
        await CreatedAsync(admin);
        var guest = await EnterAsync(admin);

        _time.Advance(TimeSpan.FromMinutes(110));
        await RunJobAsync();
        (await guest.GetAsync(Stores, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        _time.Advance(TimeSpan.FromMinutes(110));
        await RunJobAsync();
        (await CountAsync("SELECT COUNT(*) FROM platform.DemoSlot WHERE TenantId IS NOT NULL")).ShouldBe(1);

        _time.Advance(TimeSpan.FromMinutes(11));
        await RunJobAsync();

        (await CountAsync("SELECT COUNT(*) FROM platform.DemoSlot WHERE TenantId IS NOT NULL")).ShouldBe(0);
        (await CountAsync("SELECT COUNT(*) FROM platform.Tenant")).ShouldBe(0);
        var place = await RowAsync("SELECT ClaimedAtUtc, LastUsedAtUtc, ReleasedAtUtc FROM platform.DemoSlot WHERE Slug = 'demo-01'");
        place[0].ShouldBe(DBNull.Value);
        place[1].ShouldBe(DBNull.Value);
        ((DateTime)place[2]).ShouldBe(_time.GetUtcNow().UtcDateTime, TimeSpan.FromSeconds(1));

        // The cookie is good for hours yet, and the server may still remember the host.
        (await guest.GetAsync(Stores, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Its_use_is_noted_every_five_minutes_and_only_for_its_visitor()
    {
        var admin = await VisitorAsync();
        await CreatedAsync(admin);
        var guest = await EnterAsync(admin);
        var entered = await LastUsedAsync();

        _time.Advance(TimeSpan.FromMinutes(4));
        await guest.GetAsync(Stores, Ct);
        (await LastUsedAsync()).ShouldBe(entered);

        _time.Advance(TimeSpan.FromMinutes(1));
        (await Keep(SignInRows.Browser(_api, "demo-01.demo.localhost")).GetAsync(Stores, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await LastUsedAsync()).ShouldBe(entered, "a stranger was there");

        await guest.GetAsync(Stores, Ct);
        (await LastUsedAsync()).ShouldBe(entered + TimeSpan.FromMinutes(5), TimeSpan.FromSeconds(1));

        _time.Advance(TimeSpan.FromMinutes(5));
        await CodeAsync(admin);
        (await LastUsedAsync()).ShouldBe(entered + TimeSpan.FromMinutes(10), TimeSpan.FromSeconds(1));

        async Task<DateTime> LastUsedAsync() => (DateTime)(await RowAsync("SELECT LastUsedAtUtc FROM platform.DemoSlot WHERE Slug = 'demo-01'"))[0];
    }

    [Fact]
    public async Task One_that_cannot_be_cleared_does_not_keep_the_others()
    {
        var stuck = (await CreatedAsync(await VisitorAsync())).GetProperty("tenantId").GetGuid();
        await CreatedAsync(await VisitorAsync());
        _time.Advance(DemoSlot.IdleLifetime);
        // A row the procedure knows nothing of, since its column has another name.
        await ExecuteAsync("CREATE TABLE app.Stuck (RestaurantId uniqueidentifier NOT NULL REFERENCES platform.Tenant (Id))");
        try
        {
            await ExecuteAsync($"INSERT INTO app.Stuck (RestaurantId) VALUES ('{stuck}')");
            var before = await RowsAsync(stuck);

            await Should.ThrowAsync<InvalidOperationException>(() => RunJobAsync());

            (await CountAsync("SELECT COUNT(*) FROM platform.DemoSlot WHERE TenantId IS NOT NULL")).ShouldBe(1);
            (await RowsAsync(stuck)).ShouldBe(before, "all of it or nothing");
        }
        finally
        {
            await ExecuteAsync("DROP TABLE app.Stuck");
        }

        await RunJobAsync();
        (await CountAsync("SELECT COUNT(*) FROM platform.Tenant")).ShouldBe(0);
    }

    [Fact]
    public async Task A_save_under_way_is_waited_for()
    {
        var id = (await CreatedAsync(await VisitorAsync())).GetProperty("tenantId").GetGuid();
        _time.Advance(DemoSlot.IdleLifetime);
        await using var saving = await sql.OpenAsync();
        await using var transaction = (SqlTransaction)await saving.BeginTransactionAsync(Ct);
        await using (var hold = new SqlCommand("EXEC sp_getapplock @Resource = @chain, @LockMode = 'Exclusive', @LockOwner = 'Transaction'", saving, transaction))
        {
            hold.Parameters.AddWithValue("@chain", $"audit-chain:{id:N}");
            await hold.ExecuteNonQueryAsync(Ct);
        }

        var run = RunJobAsync();
        while (await CountAsync("SELECT COUNT(*) FROM sys.dm_tran_locks WHERE resource_type = 'APPLICATION' AND request_status = 'WAIT'") == 0)
        {
            run.IsCompleted.ShouldBeFalse();
            await Task.Delay(TimeSpan.FromMilliseconds(50), Ct);
        }

        (await CountAsync("SELECT COUNT(*) FROM platform.Tenant")).ShouldBe(1);

        await transaction.CommitAsync(Ct);
        await run;
        (await CountAsync("SELECT COUNT(*) FROM platform.Tenant")).ShouldBe(0);
    }

    [Fact]
    public async Task A_day_clears_it_however_busy_it_is()
    {
        var admin = await VisitorAsync();
        await CreatedAsync(admin);
        var guest = await EnterAsync(admin);
        for (var hour = 1; hour < 24; hour++)
        {
            _time.Advance(TimeSpan.FromHours(1));
            (await guest.GetAsync(Stores, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
            await RunJobAsync();
        }

        (await CountAsync("SELECT COUNT(*) FROM platform.Tenant")).ShouldBe(1);
        _time.Advance(TimeSpan.FromHours(1));
        await RunJobAsync();

        (await CountAsync("SELECT COUNT(*) FROM platform.Tenant")).ShouldBe(0);
    }

    [Fact]
    public async Task Nothing_of_it_stays_behind_and_every_audit_chain_verifies()
    {
        var admin = await VisitorAsync();
        var id = (await CreatedAsync(admin)).GetProperty("tenantId").GetGuid();
        var guest = await EnterAsync(admin);
        await OrderAndPayAsync(guest);
        (await guest.PostAsync("/api/auth/demo/owner", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await guest.PostAsJsonAsync("/api/backoffice/menu/categories", new { name = "Specials" }, Ct)).StatusCode.ShouldBe(HttpStatusCode.Created);
        var ordinary = await TenantRows.AddPlacedTenantAsync(sql, "ordinary");
        await TenantRows.AddHostAsync(sql, ordinary, "ordinary.demo.localhost");
        await TenantRows.ProvisionMenuAsync(sql, ordinary);
        _time.Advance(TimeSpan.FromMinutes(90));
        var neighbourAdmin = await VisitorAsync();
        var neighbour = (await CreatedAsync(neighbourAdmin)).GetProperty("tenantId").GetGuid();
        await RefreshSummariesAsync();
        var before = await RowsAsync(id);
        string[] used = ["rpt.SalesDay", "rpt.SalesHour", "rpt.ProductDay", "rpt.TaxDay", "app.Order", "app.Payment", "app.Customer", "app.OrderLine", "app.Membership", "app.TaxComponent", "audit.AuditLog", "ops.UserSession", "ops.OutgoingEmail", "platform.TenantHost"];
        used.ShouldAllBe(table => before[table] > 0);
        var (ordinaryRows, neighbourRows) = (await RowsAsync(ordinary), await RowsAsync(neighbour));

        _time.Advance(TimeSpan.FromMinutes(31));
        await RunJobAsync();

        (await RowsAsync(id)).Where(table => table.Value > 0).ShouldBeEmpty();
        (await CountAsync($"SELECT COUNT(*) FROM platform.Tenant WHERE Id = '{id}'")).ShouldBe(0);
        (await CountAsync("SELECT COUNT(*) FROM [identity].[User] WHERE NormalizedEmail = 'OWNER@DEMO-01.EXAMPLE.TEST'")).ShouldBe(0);
        (await CountAsync("SELECT COUNT(*) FROM [identity].[User] WHERE NormalizedEmail = 'OWNER@DEMO-02.EXAMPLE.TEST'")).ShouldBe(1);
        (await RowsAsync(ordinary)).ShouldBe(ordinaryRows);
        (await RowsAsync(neighbour)).ShouldBe(neighbourRows);
        await using var services = JobServices();
        await using var scope = services.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<AuditChainVerifier>().VerifyAllAsync(Ct)).ShouldBeEmpty();
        var entry = await scope.ServiceProvider.GetRequiredService<DemoDbContext>().AuditLog.SingleAsync(row => row.Action == "tenant.purged", Ct);
        (entry.TenantId, entry.EntityKey, entry.ActorType).ShouldBe((null, id.ToString("D"), ActorType.System));
        var changes = JsonDocument.Parse(entry.Changes!).RootElement;
        changes.GetProperty("rows").GetInt32().ShouldBe(1, "one restaurant");
        var details = changes.GetProperty("details");
        details.GetProperty("slug").GetString().ShouldBe("demo-01");
        details.GetProperty("why").GetString().ShouldBe("unused");
        details.GetProperty("auditEntries").GetInt64().ShouldBe(before["audit.AuditLog"]);
        details.GetProperty("lastAuditHash").GetString()!.Length.ShouldBe(64);
    }

    [Fact]
    public async Task A_cookie_from_the_old_restaurant_is_signed_out_at_the_next_one()
    {
        var first = await VisitorAsync();
        await CreatedAsync(first);
        var old = await EnterAsync(first);
        (await old.PostAsync("/api/auth/demo/owner", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        _time.Advance(TimeSpan.FromHours(2));
        await RunJobAsync();
        // Every other place has been free for a shorter time.
        await ExecuteAsync("UPDATE platform.DemoSlot SET ReleasedAtUtc = '2099-01-01' WHERE Slug <> 'demo-01'");
        var second = await VisitorAsync();
        (await CreatedAsync(second)).GetProperty("host").GetString().ShouldBe("demo-01.demo.localhost");

        (await old.GetAsync(Stores, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await old.GetAsync("/api/backoffice/me", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // The same browser, let into the new restaurant, still has the old one's session cookie.
        using var visit = VisitRequest(await CodeAsync(second));
        (await old.SendAsync(visit, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await old.GetAsync(Stores, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await old.GetAsync("/api/backoffice/me", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Deleting_it_gives_the_place_back_at_the_next_run()
    {
        var admin = await VisitorAsync();
        var id = (await CreatedAsync(admin)).GetProperty("tenantId").GetGuid();
        var tenant = await BodyAsync(await admin.GetAsync($"{Tenants}/{id}", Ct));
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"{Tenants}/{id}");
        request.Headers.TryAddWithoutValidation("If-Match", tenant.GetProperty("etag").GetString());
        (await admin.SendAsync(request, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await ShouldBeProblemAsync(await CreateAsync(admin, "Too Soon"), HttpStatusCode.Conflict, "demo.restaurant_used");

        await RunJobAsync();

        var after = await BodyAsync(await admin.GetAsync(Mine, Ct));
        after.GetProperty("freePlaces").GetInt32().ShouldBe(20);
        after.GetProperty("canCreate").GetBoolean().ShouldBeTrue();
        (await CreateAsync(admin, "Second Bistro")).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Only_a_visitors_restaurant_can_be_cleared_and_only_by_the_jobs_login()
    {
        var ordinary = await TenantRows.AddPlacedTenantAsync(sql, "ordinary");
        await TenantRows.ProvisionMenuAsync(sql, ordinary);
        var before = await RowsAsync(ordinary);
        var statement = $"EXEC ops.DeleteVisitorRestaurant '{ordinary}', '2026-01-01'";

        (await RefusalAsync(DbLogin.Jobs, statement)).Message.ShouldContain("isn't a visitor's");
        (await RefusalAsync(DbLogin.TenantApi, statement)).Number.ShouldBe(PermissionDenied);
        (await RefusalAsync(DbLogin.PlatformApi, statement)).Number.ShouldBe(PermissionDenied);
        (await RefusalAsync(DbLogin.Jobs, "DELETE FROM audit.AuditLog")).Number.ShouldBe(PermissionDenied);
        (await RowsAsync(ordinary)).ShouldBe(before);
    }

    private async Task<SqlException> RefusalAsync(DbLogin login, string statement)
    {
        await using var connection = await sql.OpenAsync(login);
#pragma warning disable CA2100 // The statements are the tests' own.
        await using var command = new SqlCommand(statement, connection);
#pragma warning restore CA2100
        return await Should.ThrowAsync<SqlException>(() => command.ExecuteNonQueryAsync(Ct));
    }

    private const string Path = "/api/storefront/main";

    private static async Task<HttpResponseMessage> OrderAsync(HttpClient guest)
    {
        var menu = await BodyAsync(await guest.GetAsync($"{Path}/menu", Ct));
        var item = menu.GetProperty("items").EnumerateArray().First(row => row.GetProperty("modifierGroups").GetArrayLength() == 0);
        var cart = new { orderType = "pickup", lines = new[] { new { menuItemId = item.GetProperty("id").GetGuid(), quantity = 1 } } };
        var total = (await BodyAsync(await guest.PostAsJsonAsync($"{Path}/quote", cart, Ct))).GetProperty("total");
        var contact = (await BodyAsync(await guest.GetAsync($"{Path}/checkout", Ct))).GetProperty("sample").GetProperty("contact");
        return await PlaceAsync(guest, Path, new { cart, total, contact });
    }

    private static async Task OrderAndPayAsync(HttpClient guest)
    {
        var order = await BodyAsync(await OrderAsync(guest));
        var clientSecret = order.GetProperty("payment").GetProperty("clientSecret").GetString();
        var paid = await BodyAsync(await guest.PostAsJsonAsync($"{Path}/test-payments", new { clientSecret, approve = true }, Ct));
        paid.GetProperty("state").GetString().ShouldBe("succeeded");
    }

    private async Task RefreshSummariesAsync()
    {
        await using var services = JobServices();
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SalesSummaries>().RefreshAsync(Ct);
    }

    private ServiceProvider JobServices() => sql.CreateServices(_time, services =>
    {
        services.AddLogging();
        services.AddScoped<AuditContextHolder>();
        services.AddScoped<VisitorRestaurantsJob>();
        services.AddScoped<SalesSummaries>();
    }, login: DbLogin.Jobs);

    private async Task RunJobAsync()
    {
        await using var services = JobServices();
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<AuditContextHolder>().Use(AuditContext.System($"job:{nameof(VisitorRestaurantsJob)}"));
        await scope.ServiceProvider.GetRequiredService<VisitorRestaurantsJob>().RunAsync(Ct);
    }

    private async Task<object[]> RowAsync(string query)
    {
        await using var connection = await sql.OpenAsync();
#pragma warning disable CA2100 // The queries are the tests' own.
        await using var command = new SqlCommand(query, connection);
#pragma warning restore CA2100
        await using var reader = await command.ExecuteReaderAsync(Ct);
        (await reader.ReadAsync(Ct)).ShouldBeTrue();
        var row = new object[reader.FieldCount];
        reader.GetValues(row);
        return row;
    }

    private async Task<Dictionary<string, int>> RowsAsync(Guid tenantId)
    {
        await using var connection = await sql.OpenAsync();
        await using (var scope = new SqlCommand("EXEC sp_set_session_context N'TenantId', @t", connection))
        {
            scope.Parameters.AddWithValue("@t", tenantId);
            await scope.ExecuteNonQueryAsync(Ct);
        }

        await using var command = new SqlCommand(RowsPerTable, connection);
        command.Parameters.AddWithValue("@t", tenantId);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        var rows = new Dictionary<string, int>();
        while (await reader.ReadAsync(Ct))
        {
            rows[reader.GetString(0)] = reader.GetInt32(1);
        }

        return rows;
    }
}
