using Microsoft.EntityFrameworkCore;

namespace Demo.IntegrationTests.Sql;

/// <summary>The keys of <c>platform.TenantHost</c> in SQL Server.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class TenantHostTableTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const int DuplicateKeyInUniqueIndex = 2601;

    public async ValueTask InitializeAsync() => await sql.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData("taken.demo.localhost")]
    [InlineData("TAKEN.demo.localhost")]
    public async Task A_host_belongs_to_one_tenant_whatever_its_case(string secondHost)
    {
        var first = await TenantRows.AddPlacedTenantAsync(sql, "table-first");
        var second = await TenantRows.AddPlacedTenantAsync(sql, "table-second");
        await TenantRows.AddHostAsync(sql, first, "taken.demo.localhost");

        var error = await Should.ThrowAsync<DbUpdateException>(
            () => TenantRows.AddHostAsync(sql, second, secondHost, isPrimary: false));

        SqlErrorNumber(error).ShouldBe(DuplicateKeyInUniqueIndex);
    }

    [Fact]
    public async Task A_tenant_has_many_hosts_but_one_primary()
    {
        var tenantId = await TenantRows.AddPlacedTenantAsync(sql, "table-primary");
        await TenantRows.AddHostAsync(sql, tenantId, "one.demo.localhost");
        await TenantRows.AddHostAsync(sql, tenantId, "two.example", isPrimary: false);

        var error = await Should.ThrowAsync<DbUpdateException>(
            () => TenantRows.AddHostAsync(sql, tenantId, "three.example", isPrimary: true));

        SqlErrorNumber(error).ShouldBe(DuplicateKeyInUniqueIndex);
    }

    private static int SqlErrorNumber(DbUpdateException error) =>
        error.InnerException.ShouldBeOfType<Microsoft.Data.SqlClient.SqlException>().Number;
}
