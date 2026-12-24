using Demo.Data.Tenancy;
using Demo.Platform.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Internal;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.Sql;

[Collection(SqlServerCollectionDefinition.Name)]
public sealed class TenantHostLookupTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 8, 8, 0, 0, TimeSpan.Zero));

    public async ValueTask InitializeAsync() => await sql.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Returns_the_tenant_that_owns_a_host()
    {
        await using var services = sql.CreateServices(_time, UseFakeClock);
        var tenantId = await TenantRows.AddPlacedTenantAsync(sql, "host-found");
        await TenantRows.AddHostAsync(sql, tenantId, "found.demo.localhost");

        (await FindAsync(services, "found.demo.localhost")).ShouldBe(tenantId);
    }

    [Theory]
    [InlineData(TenantStatus.Suspended)]
    [InlineData(TenantStatus.Deleted)]
    public async Task Does_not_serve_a_tenant_that_is_not_active(TenantStatus status)
    {
        await using var services = sql.CreateServices(_time, UseFakeClock);
        var tenantId = await TenantRows.AddPlacedTenantAsync(sql, "host-inactive");
        await TenantRows.AddHostAsync(sql, tenantId, "inactive.demo.localhost");
        await TenantRows.SetStatusAsync(sql, tenantId, status);

        (await FindAsync(services, "inactive.demo.localhost")).ShouldBeNull();
    }

    [Fact]
    public async Task Forgetting_a_host_drops_an_unknown_answer_at_once()
    {
        await using var services = sql.CreateServices(_time, UseFakeClock);
        var tenantId = await TenantRows.AddPlacedTenantAsync(sql, "host-back");
        await TenantRows.AddHostAsync(sql, tenantId, "back.demo.localhost");
        await TenantRows.SetStatusAsync(sql, tenantId, TenantStatus.Suspended);
        (await FindAsync(services, "back.demo.localhost")).ShouldBeNull();
        await TenantRows.SetStatusAsync(sql, tenantId, TenantStatus.Active);

        await Lookup(services).ForgetHostAsync("back.demo.localhost", TestContext.Current.CancellationToken);

        (await FindAsync(services, "back.demo.localhost")).ShouldBe(tenantId);
    }

    [Fact]
    public async Task Returns_null_for_a_host_no_tenant_owns()
    {
        await using var services = sql.CreateServices(_time, UseFakeClock);

        (await FindAsync(services, "nobody.demo.localhost")).ShouldBeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(254)]
    public async Task Answers_a_host_dns_cannot_hold_without_a_query(int length)
    {
        await using var services = sql.CreateServices(_time, services => { UseFakeClock(services); RecordingConnectionFactory.Register(services); });
        var recorder = services.GetRequiredService<RecordingConnectionFactory>();

        (await FindAsync(services, new string('a', length))).ShouldBeNull();

        recorder.Keys.ShouldBeEmpty();
    }

    [Fact]
    public async Task Serves_a_known_host_from_the_cache_for_five_minutes()
    {
        await using var services = sql.CreateServices(_time, UseFakeClock);
        var tenantId = await TenantRows.AddPlacedTenantAsync(sql, "host-cached");
        await TenantRows.AddHostAsync(sql, tenantId, "cached.demo.localhost");
        (await FindAsync(services, "cached.demo.localhost")).ShouldBe(tenantId);
        await DeleteHostsAsync(tenantId);

        _time.Advance(TimeSpan.FromMinutes(5) - TimeSpan.FromSeconds(1));
        var cached = await FindAsync(services, "cached.demo.localhost");
        _time.Advance(TimeSpan.FromSeconds(1));
        var expired = await FindAsync(services, "cached.demo.localhost");

        cached.ShouldBe(tenantId);
        expired.ShouldBeNull();
    }

    [Fact]
    public async Task Serves_an_unknown_host_from_the_cache_for_thirty_seconds()
    {
        await using var services = sql.CreateServices(_time, UseFakeClock);
        var tenantId = await TenantRows.AddPlacedTenantAsync(sql, "host-late");
        (await FindAsync(services, "late.demo.localhost")).ShouldBeNull();
        await TenantRows.AddHostAsync(sql, tenantId, "late.demo.localhost");

        _time.Advance(TimeSpan.FromSeconds(30) - TimeSpan.FromSeconds(1));
        var cached = await FindAsync(services, "late.demo.localhost");
        _time.Advance(TimeSpan.FromSeconds(1));
        var found = await FindAsync(services, "late.demo.localhost");

        cached.ShouldBeNull();
        found.ShouldBe(tenantId);
    }

    [Fact]
    public async Task Forgetting_a_tenant_drops_its_cached_hosts_but_not_other_tenants()
    {
        await using var services = sql.CreateServices(_time, UseFakeClock);
        var forgotten = await TenantRows.AddPlacedTenantAsync(sql, "host-forgotten");
        var kept = await TenantRows.AddPlacedTenantAsync(sql, "host-kept");
        await TenantRows.AddHostAsync(sql, forgotten, "forgotten.demo.localhost");
        await TenantRows.AddHostAsync(sql, kept, "kept.demo.localhost");
        await FindAsync(services, "forgotten.demo.localhost");
        await FindAsync(services, "kept.demo.localhost");
        await DeleteHostsAsync(forgotten);
        await DeleteHostsAsync(kept);

        await Lookup(services).ForgetTenantAsync(forgotten, TestContext.Current.CancellationToken);

        (await FindAsync(services, "forgotten.demo.localhost")).ShouldBeNull();
        (await FindAsync(services, "kept.demo.localhost")).ShouldBe(kept);
    }

    [Fact]
    public async Task Repeated_and_concurrent_lookups_of_one_host_share_one_query()
    {
        await using var services = sql.CreateServices(_time, services => { UseFakeClock(services); RecordingConnectionFactory.Register(services); });
        var tenantId = await TenantRows.AddPlacedTenantAsync(sql, "host-shared");
        await TenantRows.AddHostAsync(sql, tenantId, "shared.demo.localhost");
        var recorder = services.GetRequiredService<RecordingConnectionFactory>();

        var concurrent = await Task.WhenAll(Enumerable.Range(0, 20)
            .Select(_ => FindAsync(services, "shared.demo.localhost")));
        var repeated = await FindAsync(services, "shared.demo.localhost");

        concurrent.ShouldAllBe(found => found == tenantId);
        repeated.ShouldBe(tenantId);
        recorder.Keys.Count.ShouldBe(1);
    }

    // The hybrid cache keeps entries in a memory cache, which reads its own clock rather than the TimeProvider.
    private void UseFakeClock(IServiceCollection services) =>
        services.AddMemoryCache(options => options.Clock = new FakeClock(_time));

    private static ITenantHostLookup Lookup(IServiceProvider services) => services.GetRequiredService<ITenantHostLookup>();

    private static async Task<Guid?> FindAsync(IServiceProvider services, string host) =>
        (await Lookup(services).FindTenantAsync(host, TestContext.Current.CancellationToken))?.Id;

    private async Task DeleteHostsAsync(Guid tenantId)
    {
        await using var connection = await sql.OpenAsync();
        await using var command = new SqlCommand("DELETE FROM platform.TenantHost WHERE TenantId = @tenantId", connection);
        command.Parameters.AddWithValue("@tenantId", tenantId);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private sealed class FakeClock(TimeProvider time) : ISystemClock
    {
        public DateTimeOffset UtcNow => time.GetUtcNow();
    }
}
