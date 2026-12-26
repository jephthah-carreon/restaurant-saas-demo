using System.Data;
using Demo.Data;
using Demo.Data.Connections;
using Demo.Platform.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Sql;

/// <summary>Row-level security as the tenant API login sees it, on EF Core's connections and on plain ones.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class RowLevelSecurityTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const int BlockedByPolicy = 33504;
    private const int ReadOnlySessionKey = 15664;

    private ServiceProvider _services = null!;
    private Guid _tenantA;
    private Guid _tenantB;
    private Guid _storeA;
    private Guid _storeB;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _services = sql.CreateServices(TimeProvider.System);
        _tenantA = await TenantRows.AddPlacedTenantAsync(sql, "rls-a");
        _tenantB = await TenantRows.AddPlacedTenantAsync(sql, "rls-b");
        _storeA = await AddStoreAsync(_tenantA, "a-main");
        _storeB = await AddStoreAsync(_tenantB, "b-main");
    }

    public async ValueTask DisposeAsync() => await _services.DisposeAsync();

    [Fact]
    public async Task A_connection_whose_tenant_could_not_be_set_is_closed()
    {
        await using var scope = _services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(_tenantA);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        // The tenant is there and read-only, so setting it again fails.
        await using var connection = await OpenInTenantAsync(_tenantB);
        var opened = new ConnectionEndEventData(null!, null!, connection, db, Guid.NewGuid(), true, DateTimeOffset.UtcNow, TimeSpan.Zero);

        (await NumberOfAsync(() => new TenantSessionInterceptor().ConnectionOpenedAsync(connection, opened, TestContext.Current.CancellationToken)))
            .ShouldBe(ReadOnlySessionKey);

        connection.State.ShouldBe(ConnectionState.Closed);
    }

    [Fact]
    public async Task With_no_tenant_set_the_tenant_api_login_reads_no_rows()
    {
        await using var connection = await sql.OpenAsync(DbLogin.TenantApi);

        (await ScalarAsync<int>(connection, "SELECT COUNT(*) FROM app.Store")).ShouldBe(0);
    }

    [Fact]
    public async Task With_no_tenant_set_the_tenant_api_login_cannot_insert()
    {
        await using var connection = await sql.OpenAsync(DbLogin.TenantApi);

        (await NumberOfAsync(() => InsertStoreAsync(connection, _tenantA, "a-raw"))).ShouldBe(BlockedByPolicy);
    }

    [Fact]
    public async Task A_tenant_reads_only_its_own_rows_with_raw_sql_through_ef_core()
    {
        var slugs = await InTenantAsync(_tenantA, db => db.Database
            .SqlQuery<string>($"SELECT Slug AS [Value] FROM app.Store")
            .ToListAsync(TestContext.Current.CancellationToken));

        slugs.ShouldBe(["a-main"]);
    }

    [Fact]
    public async Task A_tenant_reads_only_its_own_rows_through_ef_core_without_async()
    {
        var slugs = await InTenantAsync(_tenantA, db => Task.FromResult(db.Database
            .SqlQuery<string>($"SELECT Slug AS [Value] FROM app.Store")
            .ToList()));

        slugs.ShouldBe(["a-main"]);
    }

    [Fact]
    public async Task A_tenant_reads_only_its_own_rows_on_a_plain_connection()
    {
        await using var connection = await OpenInTenantAsync(_tenantA);

        (await ScalarAsync<string>(connection, "SELECT STRING_AGG(Slug, ',') FROM app.Store")).ShouldBe("a-main");
    }

    [Fact]
    public async Task A_tenant_cannot_update_or_delete_another_tenants_rows()
    {
        await using (var connection = await OpenInTenantAsync(_tenantA))
        {
            (await ExecuteAsync(connection, "UPDATE app.Store SET Name = N'Taken' WHERE Id = @id", _storeB)).ShouldBe(0);
            (await ExecuteAsync(connection, "DELETE FROM app.Store WHERE Id = @id", _storeB)).ShouldBe(0);
        }

        await using var jobs = await sql.OpenAsync(DbLogin.Jobs);
        (await ScalarAsync<string>(jobs, $"SELECT Name FROM app.Store WHERE Id = '{_storeB}'")).ShouldBe("Store b-main");
    }

    [Fact]
    public async Task A_tenant_cannot_insert_a_row_for_another_tenant()
    {
        await using var connection = await OpenInTenantAsync(_tenantA);

        (await NumberOfAsync(() => InsertStoreAsync(connection, _tenantB, "b-planted"))).ShouldBe(BlockedByPolicy);
    }

    [Fact]
    public async Task A_tenant_cannot_move_its_rows_to_another_tenant_with_raw_sql()
    {
        await using var connection = await OpenInTenantAsync(_tenantA);

        (await NumberOfAsync(() => ExecuteAsync(connection, $"UPDATE app.Store SET TenantId = '{_tenantB}' WHERE Id = @id", _storeA)))
            .ShouldBe(BlockedByPolicy);
        (await TenantOfAsync(_storeA)).ShouldBe(_tenantA);
    }

    [Fact]
    public async Task A_tenant_cannot_move_its_rows_to_another_tenant_with_execute_update()
    {
        var tenantB = _tenantB;

        var thrown = await Should.ThrowAsync<SqlException>(() => InTenantAsync(_tenantA, db => db.Stores
            .ExecuteUpdateAsync(setters => setters.SetProperty(store => store.TenantId, tenantB), TestContext.Current.CancellationToken)));

        thrown.Number.ShouldBe(BlockedByPolicy);
        (await TenantOfAsync(_storeA)).ShouldBe(_tenantA);
    }

    [Fact]
    public async Task A_pooled_connection_reused_for_another_tenant_holds_only_the_new_tenant()
    {
        await using var services = PrivatePoolServices();

        var first = await SessionAsync(services, _tenantA);
        var second = await SessionAsync(services, _tenantB);

        second.Spid.ShouldBe(first.Spid);
        first.ShouldBe(new Session(first.Spid, _tenantA, "a-main"));
        second.ShouldBe(new Session(first.Spid, _tenantB, "b-main"));
    }

    [Fact]
    public async Task A_pooled_connection_reused_with_no_tenant_holds_no_tenant()
    {
        await using var services = PrivatePoolServices();

        var first = await SessionAsync(services, _tenantA);
        var second = await SessionAsync(services, null);

        second.ShouldBe(new Session(first.Spid, null, null));
    }

    [Fact]
    public async Task The_tenant_ef_core_sets_cannot_be_changed_on_its_connection()
    {
        var tenantB = _tenantB;

        var thrown = await Should.ThrowAsync<SqlException>(() => InTenantAsync(_tenantA, db => db.Database.ExecuteSqlAsync(
            $"EXEC sys.sp_set_session_context @key = N'TenantId', @value = {tenantB}", TestContext.Current.CancellationToken)));

        thrown.Number.ShouldBe(ReadOnlySessionKey);
    }

    [Theory]
    [InlineData(DbLogin.PlatformApi)]
    [InlineData(DbLogin.Jobs)]
    [InlineData(DbLogin.Migrator)]
    public async Task The_cross_tenant_logins_read_every_tenant_with_no_tenant_set(DbLogin login)
    {
        await using var connection = await sql.OpenAsync(login);

        (await ScalarAsync<int>(connection, "SELECT COUNT(*) FROM app.Store")).ShouldBe(2);
    }

    private ServiceProvider PrivatePoolServices()
    {
        var connectionString = new SqlConnectionStringBuilder(sql.ConnectionStringFor(DbLogin.TenantApi))
        {
            ApplicationName = $"rls-pool-{Guid.NewGuid():N}",
        }.ConnectionString;

        return sql.CreateServices(TimeProvider.System, services => services.AddSingleton<IConfiguration>(
            new ConfigurationBuilder().AddInMemoryCollection([new("ConnectionStrings:Demo", connectionString)]).Build()));
    }

    private static async Task<Session> SessionAsync(IServiceProvider services, Guid? tenantId)
    {
        await using var scope = services.CreateAsyncScope();
        if (tenantId is { } id)
        {
            scope.ServiceProvider.GetRequiredService<TenantContext>().Use(id);
        }

        var row = await scope.ServiceProvider.GetRequiredService<DemoDbContext>().Database
            .SqlQuery<SessionRow>($"""
                SELECT CAST(@@SPID AS int) AS Spid,
                    CAST(SESSION_CONTEXT(N'TenantId') AS uniqueidentifier) AS TenantId,
                    (SELECT STRING_AGG(Slug, ',') FROM app.Store) AS Slugs
                """)
            .SingleAsync(TestContext.Current.CancellationToken);
        return new Session(row.Spid, row.TenantId, row.Slugs);
    }

    private async Task<Guid> AddStoreAsync(Guid tenantId, string slug) => await InTenantAsync(tenantId, async db =>
    {
        var store = new Store { Slug = slug, Name = $"Store {slug}", TimeZone = "America/Chicago", TaxMarket = Market.US };
        db.Stores.Add(store);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return store.Id;
    });

    private async Task<T> InTenantAsync<T>(Guid tenantId, Func<DemoDbContext, Task<T>> work)
    {
        await using var scope = _services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        return await work(scope.ServiceProvider.GetRequiredService<DemoDbContext>());
    }

    private async Task<Guid> TenantOfAsync(Guid storeId)
    {
        await using var jobs = await sql.OpenAsync(DbLogin.Jobs);
        return await ScalarAsync<Guid>(jobs, $"SELECT TenantId FROM app.Store WHERE Id = '{storeId}'");
    }

    private async Task<SqlConnection> OpenInTenantAsync(Guid tenantId)
    {
        var connection = await sql.OpenAsync(DbLogin.TenantApi);
        await SetTenantAsync(connection, tenantId);
        return connection;
    }

    private static async Task<int> SetTenantAsync(SqlConnection connection, Guid tenantId)
    {
        await using var command = new SqlCommand(
            "EXEC sys.sp_set_session_context @key = N'TenantId', @value = @tenantId, @read_only = 1", connection);
        command.Parameters.AddWithValue("@tenantId", tenantId);
        return await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<int> InsertStoreAsync(SqlConnection connection, Guid tenantId, string slug)
    {
        await using var command = new SqlCommand("""
            INSERT INTO app.Store (Id, TenantId, Slug, Name, TimeZone, TaxMarket, CloseoutHour, Status, CreatedAtUtc, UpdatedAtUtc)
            VALUES (NEWID(), @tenantId, @slug, @slug, 'America/Chicago', 'US', 4, 'Active', SYSUTCDATETIME(), SYSUTCDATETIME())
            """, connection);
        command.Parameters.AddWithValue("@tenantId", tenantId);
        command.Parameters.AddWithValue("@slug", slug);
        return await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<int> ExecuteAsync(SqlConnection connection, string sql, Guid id)
    {
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@id", id);
        return await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<T> ScalarAsync<T>(SqlConnection connection, string sql)
    {
        await using var command = new SqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    private static async Task<int> NumberOfAsync(Func<Task> action) => (await Should.ThrowAsync<SqlException>(action)).Number;

    private sealed record SessionRow(int Spid, Guid? TenantId, string? Slugs);

    private sealed record Session(int Spid, Guid? TenantId, string? Slugs);
}
