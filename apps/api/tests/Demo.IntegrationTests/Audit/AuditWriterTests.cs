using System.Text.Json;
using Demo.Data;
using Demo.Data.Audit;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Audit;
using Demo.Platform.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Audit;

/// <summary>D5.3 (2), (3), D1.2n: business-intent entries, bulk writes with a summary, and an append-only log.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class AuditWriterTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const int PermissionDenied = 229;

    private Guid _tenant;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "writer");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task A_recorded_intent_is_saved_with_the_change_it_explains()
    {
        var storeId = await AddStoreAsync("chicago");

        await InTenantAsync(async (db, services) =>
        {
            (await db.Stores.SingleAsync(row => row.Id == storeId, TestContext.Current.CancellationToken)).Name = "Chicago Loop";
            services.GetRequiredService<IAuditWriter>().Record(new AuditIntent(
                "store.renamed", nameof(Store), storeId.ToString(), Reason: "Rebranding", Details: new { Signage = "new" }));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        var entries = await EntriesAsync();
        var intent = entries.Single(row => row.Action == "store.renamed");
        intent.Reason.ShouldBe("Rebranding");
        intent.EntityKey.ShouldBe(storeId.ToString());
        intent.ActorType.ShouldBe(ActorType.System);
        JsonDocument.Parse(intent.Changes!).RootElement.GetProperty("signage").GetString().ShouldBe("new");
        entries.ShouldContain(row => row.Action == "store.updated");
    }

    [Fact]
    public async Task An_intent_with_no_other_change_is_written_on_its_own()
    {
        await InTenantAsync((_, services) => services.GetRequiredService<IAuditWriter>()
            .WriteAsync(new AuditIntent("support.write_refused", Reason: "Read-only session"), TestContext.Current.CancellationToken));

        (await EntriesAsync()).ShouldHaveSingleItem().Action.ShouldBe("support.write_refused");
    }

    [Fact]
    public async Task An_intent_without_an_audit_context_fails()
    {
        await using var services = sql.CreateServices(
            TimeProvider.System, services => services.AddScoped<AuditContextHolder>(), login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);

        Should.Throw<AuditContextMissingException>(() =>
            scope.ServiceProvider.GetRequiredService<IAuditWriter>().Record(new AuditIntent("store.renamed")));
    }

    [Fact]
    public async Task A_bulk_update_writes_one_summary_with_the_rows_it_touched()
    {
        await AddStoreAsync("boston");
        await AddStoreAsync("denver");

        var rows = await InTenantAsync((db, services) => services.GetRequiredService<BulkAudit>().ExecuteUpdateAsync(
            db.Stores,
            setters => setters.SetProperty(store => store.TimeZone, "UTC"),
            new AuditIntent("store.bulk_time_zone_changed", Reason: "Tidy-up"),
            TestContext.Current.CancellationToken));

        rows.ShouldBe(2);
        var summary = (await EntriesAsync()).Single(row => row.Action == "store.bulk_time_zone_changed");
        summary.EntityType.ShouldBe(nameof(Store));
        JsonDocument.Parse(summary.Changes!).RootElement.GetProperty("rows").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task A_bulk_delete_and_raw_sql_write_summaries_too()
    {
        await AddStoreAsync("erie");

        await InTenantAsync(async (db, services) =>
        {
            var bulk = services.GetRequiredService<BulkAudit>();
            await bulk.ExecuteSqlAsync(
                $"UPDATE app.Store SET Name = N'Erie PA' WHERE Slug = 'erie'", new AuditIntent("store.bulk_renamed"), TestContext.Current.CancellationToken);
            return await bulk.ExecuteDeleteAsync(
                db.Stores.Where(store => store.Slug == "erie"), new AuditIntent("store.bulk_deleted"), TestContext.Current.CancellationToken);
        });

        var actions = (await EntriesAsync()).Select(row => row.Action).ToList();
        actions.ShouldContain("store.bulk_renamed");
        actions.ShouldContain("store.bulk_deleted");
        (await InTenantAsync((db, _) => db.Stores.CountAsync(TestContext.Current.CancellationToken))).ShouldBe(0);
    }

    [Fact]
    public async Task A_bulk_write_whose_summary_cannot_be_written_is_rolled_back()
    {
        await AddStoreAsync("fargo");
        await using var services = sql.CreateServices(
            TimeProvider.System,
            services => services.AddScoped(_ =>
            {
                var holder = new AuditContextHolder();
                holder.Use(AuditContext.System(new string('x', 300)));
                return holder;
            }),
            login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();

        await Should.ThrowAsync<DbUpdateException>(() => scope.ServiceProvider.GetRequiredService<BulkAudit>().ExecuteUpdateAsync(
            db.Stores, setters => setters.SetProperty(store => store.Name, "Lost"), new AuditIntent("store.bulk_renamed"),
            TestContext.Current.CancellationToken));
        scope.ServiceProvider.GetRequiredService<AuditContextHolder>().Current.ShouldNotBeNull();
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        (await InTenantAsync((db, _) => db.Stores.Select(store => store.Name).SingleAsync(TestContext.Current.CancellationToken)))
            .ShouldBe("fargo");
        (await EntriesAsync()).ShouldNotContain(row => row.Action == "store.bulk_renamed");
    }

    [Fact]
    public async Task An_intent_too_long_for_the_log_is_refused_before_anything_is_saved()
    {
        await InTenantAsync((_, services) =>
        {
            Should.Throw<ArgumentException>(() => services.GetRequiredService<IAuditWriter>()
                .Record(new AuditIntent("store.renamed", Reason: new string('r', 501))))
                .ParamName.ShouldBe("Reason");
            return Task.CompletedTask;
        });
    }

    [Theory]
    [InlineData(DbLogin.TenantApi)]
    [InlineData(DbLogin.PlatformApi)]
    [InlineData(DbLogin.Jobs)]
    public async Task The_app_logins_can_add_and_read_audit_rows_but_never_change_or_remove_them(DbLogin login)
    {
        await InTenantAsync((_, services) => services.GetRequiredService<IAuditWriter>()
            .WriteAsync(new AuditIntent("probe.written"), TestContext.Current.CancellationToken));
        await using var connection = await sql.OpenAsync(login);
        await using var permissions = new SqlCommand(
            "SELECT STRING_AGG(permission_name, ',') WITHIN GROUP (ORDER BY permission_name) FROM fn_my_permissions('audit.AuditLog', 'OBJECT') WHERE subentity_name = ''",
            connection);

        ((string)(await permissions.ExecuteScalarAsync(TestContext.Current.CancellationToken))!).ShouldBe("INSERT,SELECT");

        (await DeniedAsync(connection, "UPDATE audit.AuditLog SET Action = 'probe.changed'")).ShouldBe(PermissionDenied);
        (await DeniedAsync(connection, "DELETE FROM audit.AuditLog")).ShouldBe(PermissionDenied);
        (await DeniedAsync(connection, "TRUNCATE TABLE audit.AuditLog")).ShouldBeOneOf(PermissionDenied, 1088, 3701);
        (await EntriesAsync()).ShouldHaveSingleItem().Action.ShouldBe("probe.written");
    }

    private static async Task<int> DeniedAsync(SqlConnection connection, string statement)
    {
        await using var command = new SqlCommand(statement, connection);
        return (await Should.ThrowAsync<SqlException>(() => command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken))).Number;
    }

    private Task<List<AuditLogEntry>> EntriesAsync() => InTenantAsync((db, _) => db.AuditLog
        .Where(row => row.TenantId == _tenant).OrderBy(row => row.OccurredAtUtc).ToListAsync(TestContext.Current.CancellationToken));

    private Task<Guid> AddStoreAsync(string slug) => InTenantAsync(async (db, _) =>
    {
        var store = new Store { Slug = slug, Name = slug, TimeZone = "America/Chicago", TaxMarket = Market.US };
        db.Stores.Add(store);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return store.Id;
    });

    private async Task InTenantAsync(Func<DemoDbContext, IServiceProvider, Task> work) => await InTenantAsync<int>(async (db, services) =>
    {
        await work(db, services);
        return 0;
    });

    private async Task<T> InTenantAsync<T>(Func<DemoDbContext, IServiceProvider, Task<T>> work)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenant);
        return await work(scope.ServiceProvider.GetRequiredService<DemoDbContext>(), scope.ServiceProvider);
    }
}
