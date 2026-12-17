using Demo.Data;
using Demo.Platform.Actors;
using Demo.Platform.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.Sql;

[Collection(SqlServerCollectionDefinition.Name)]
public sealed class StandardColumnsTests(SqlServerFixture sql) : IAsyncLifetime
{
    private static readonly DateTime _created = new(2026, 12, 6, 8, 0, 0, DateTimeKind.Utc);

    private readonly FakeTimeProvider _time = new(_created);

    public async ValueTask InitializeAsync() => await sql.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Saving_a_new_row_stamps_both_times_and_the_actor()
    {
        var actorId = Guid.NewGuid();
        await using var services = sql.CreateServices(
            _time, services => services.AddScoped<ICurrentActor>(_ => new FixedActor(actorId)), DbLogin.PlatformApi);

        var tenantId = await AddTenantAsync(services, "stamp-new");
        var saved = await ReadAsync(services, tenantId);

        saved.CreatedAtUtc.ShouldBe(_created);
        saved.CreatedAtUtc.Kind.ShouldBe(DateTimeKind.Utc);
        saved.UpdatedAtUtc.ShouldBe(_created);
        saved.CreatedBy.ShouldBe(actorId);
        saved.UpdatedBy.ShouldBe(actorId);
        saved.RowVersion.ShouldNotBeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Saving_a_change_stamps_the_update_and_keeps_the_creation(bool saveAsync)
    {
        var creator = Guid.NewGuid();
        var editor = Guid.NewGuid();
        var actor = new FixedActor(creator);
        await using var services = sql.CreateServices(_time, services => services.AddScoped<ICurrentActor>(_ => actor), DbLogin.PlatformApi);
        var tenantId = await AddTenantAsync(services, "stamp-change");
        var before = await ReadAsync(services, tenantId);
        _time.Advance(TimeSpan.FromMinutes(1));
        actor.Id = editor;

        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
            var tenant = await db.Tenants.SingleAsync(row => row.Id == tenantId, TestContext.Current.CancellationToken);
            tenant.Name = "Renamed";
            await SaveAsync(db, saveAsync);
        }

        var after = await ReadAsync(services, tenantId);
        after.CreatedAtUtc.ShouldBe(_created);
        after.CreatedBy.ShouldBe(creator);
        after.UpdatedAtUtc.ShouldBe(_created.AddMinutes(1));
        after.UpdatedBy.ShouldBe(editor);
        after.RowVersion.ShouldNotBe(before.RowVersion);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Saving_a_detached_row_keeps_the_creation(bool saveAsync)
    {
        var creator = Guid.NewGuid();
        var editor = Guid.NewGuid();
        var actor = new FixedActor(creator);
        await using var services = sql.CreateServices(_time, services => services.AddScoped<ICurrentActor>(_ => actor), DbLogin.PlatformApi);
        var tenantId = await AddTenantAsync(services, "stamp-detached");
        var before = await ReadAsync(services, tenantId);
        _time.Advance(TimeSpan.FromMinutes(1));
        actor.Id = editor;

        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
            var detached = new Tenant { Id = tenantId, Slug = before.Slug, Name = "Renamed", Market = before.Market, Currency = before.Currency, TimeZone = before.TimeZone };
            db.Tenants.Update(detached);
            db.Entry(detached).Property(row => row.RowVersion).OriginalValue = before.RowVersion;
            await SaveAsync(db, saveAsync);
        }

        var after = await ReadAsync(services, tenantId);
        after.Name.ShouldBe("Renamed");
        after.CreatedAtUtc.ShouldBe(_created);
        after.CreatedBy.ShouldBe(creator);
        after.UpdatedAtUtc.ShouldBe(_created.AddMinutes(1));
        after.UpdatedBy.ShouldBe(editor);
    }

    [Fact]
    public async Task System_work_leaves_the_actor_columns_empty()
    {
        await using var services = sql.CreateServices(_time, login: DbLogin.PlatformApi);

        var saved = await ReadAsync(services, await AddTenantAsync(services, "stamp-system"));

        saved.CreatedBy.ShouldBeNull();
        saved.UpdatedBy.ShouldBeNull();
    }

    [Fact]
    public async Task Keys_ascend_in_sql_server_order_as_rows_are_added()
    {
        await using var services = sql.CreateServices(_time, login: DbLogin.PlatformApi);
        string[] slugs = ["order-1", "order-2", "order-3", "order-4", "order-5"];
        foreach (var slug in slugs)
        {
            await AddTenantAsync(services, slug);
        }

        await using var connection = await sql.OpenAsync();
        await using var command = new SqlCommand("SELECT Slug FROM platform.Tenant ORDER BY Id", connection);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var inKeyOrder = new List<string>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            inKeyOrder.Add(reader.GetString(0));
        }

        inKeyOrder.ShouldBe(slugs);
    }

    private static async Task<Guid> AddTenantAsync(IServiceProvider services, string slug)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var tenant = TenantRows.NewTenant(slug);
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return tenant.Id;
    }

    private static async Task SaveAsync(DemoDbContext db, bool saveAsync)
    {
        if (saveAsync)
        {
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
        else
        {
            db.SaveChanges();
        }
    }

    private static async Task<Tenant> ReadAsync(IServiceProvider services, Guid tenantId)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        return await db.Tenants.AsNoTracking().SingleAsync(row => row.Id == tenantId, TestContext.Current.CancellationToken);
    }

    private sealed class FixedActor(Guid id) : ICurrentActor
    {
        public Guid? Id { get; set; } = id;
    }
}
