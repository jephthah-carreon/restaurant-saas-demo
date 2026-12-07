using Demo.Data.Connections;
using Demo.Platform.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.Sql;

[Collection(SqlServerCollectionDefinition.Name)]
public sealed class TenantCatalogTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 6, 8, 0, 0, TimeSpan.Zero));

    public async ValueTask InitializeAsync() => await sql.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Returns_the_placement_of_a_catalogued_tenant()
    {
        await using var services = sql.CreateServices(_time);
        var tenantId = await TenantRows.AddPlacedTenantAsync(services, "catalog-found");

        var placement = await Catalog(services).GetPlacementAsync(tenantId, TestContext.Current.CancellationToken);

        placement.ShouldBe(new TenantPlacementInfo(
            tenantId, DatabaseKeys.Main, TenantRows.Region, PlacementTier.Shared, PlacementState.Active));
    }

    [Fact]
    public async Task Returns_null_for_a_tenant_the_catalog_does_not_have()
    {
        await using var services = sql.CreateServices(_time);

        var placement = await Catalog(services).GetPlacementAsync(Guid.NewGuid(), TestContext.Current.CancellationToken);

        placement.ShouldBeNull();
    }

    [Fact]
    public async Task Serves_a_placement_from_the_cache_for_five_minutes()
    {
        await using var services = sql.CreateServices(_time);
        var catalog = Catalog(services);
        var tenantId = await TenantRows.AddPlacedTenantAsync(services, "catalog-cached");
        (await catalog.GetPlacementAsync(tenantId, TestContext.Current.CancellationToken)).ShouldNotBeNull();
        await DeletePlacementAsync(tenantId);

        _time.Advance(TimeSpan.FromMinutes(5) - TimeSpan.FromTicks(1));
        var cached = await catalog.GetPlacementAsync(tenantId, TestContext.Current.CancellationToken);
        _time.Advance(TimeSpan.FromTicks(1));
        var expired = await catalog.GetPlacementAsync(tenantId, TestContext.Current.CancellationToken);

        cached.ShouldNotBeNull();
        expired.ShouldBeNull();
    }

    [Fact]
    public async Task Finds_a_tenant_as_soon_as_it_is_catalogued()
    {
        await using var services = sql.CreateServices(_time);
        var catalog = Catalog(services);
        var tenantId = await TenantRows.AddPlacedTenantAsync(services, "catalog-late");
        await DeletePlacementAsync(tenantId);
        (await catalog.GetPlacementAsync(tenantId, TestContext.Current.CancellationToken)).ShouldBeNull();

        await RestorePlacementAsync(tenantId);
        var placement = await catalog.GetPlacementAsync(tenantId, TestContext.Current.CancellationToken);

        placement.ShouldNotBeNull();
    }

    [Fact]
    public async Task Concurrent_lookups_of_one_tenant_share_one_query()
    {
        await using var services = sql.CreateServices(_time, RecordingConnectionFactory.Register);
        var catalog = Catalog(services);
        var tenantId = await TenantRows.AddPlacedTenantAsync(services, "catalog-shared");
        var recorder = services.GetRequiredService<RecordingConnectionFactory>();
        var connectionsBefore = recorder.Keys.Count;

        var placements = await Task.WhenAll(Enumerable.Range(0, 20)
            .Select(_ => catalog.GetPlacementAsync(tenantId, TestContext.Current.CancellationToken)));

        placements.ShouldAllBe(placement => placement != null && placement.TenantId == tenantId);
        (recorder.Keys.Count - connectionsBefore).ShouldBe(1);
    }

    [Fact]
    public async Task Drops_expired_placements_of_tenants_not_looked_up_again()
    {
        await using var services = sql.CreateServices(_time);
        var catalog = (TenantCatalog)Catalog(services);
        var gone = await TenantRows.AddPlacedTenantAsync(services, "catalog-gone");
        var next = await TenantRows.AddPlacedTenantAsync(services, "catalog-next");
        await catalog.GetPlacementAsync(gone, TestContext.Current.CancellationToken);
        catalog.CachedCount.ShouldBe(1);

        _time.Advance(TimeSpan.FromMinutes(5));
        await catalog.GetPlacementAsync(next, TestContext.Current.CancellationToken);

        catalog.CachedCount.ShouldBe(1);
    }

    private static ITenantCatalog Catalog(IServiceProvider services) => services.GetRequiredService<ITenantCatalog>();

    private Task DeletePlacementAsync(Guid tenantId) =>
        ExecuteAsync("DELETE FROM platform.TenantPlacement WHERE TenantId = @tenantId", tenantId);

    private Task RestorePlacementAsync(Guid tenantId) => ExecuteAsync("""
        INSERT INTO platform.TenantPlacement (TenantId, DatabaseKey, Region, Tier, State, CreatedAtUtc, UpdatedAtUtc)
        VALUES (@tenantId, 'main', 'local', 'Shared', 'Active', SYSUTCDATETIME(), SYSUTCDATETIME())
        """, tenantId);

    private async Task ExecuteAsync(string statement, Guid tenantId)
    {
        await using var connection = await sql.OpenAsync();
        await using var command = new SqlCommand(statement, connection);
        command.Parameters.AddWithValue("@tenantId", tenantId);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }
}
