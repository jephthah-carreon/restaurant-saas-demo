using System.Net;
using System.Net.Http.Json;
using Demo.IntegrationTests.Sql;

namespace Demo.IntegrationTests.Connections;

/// <summary>
/// Requests on the admin host connect as the platform API login, which reads across tenants; requests on a tenant's host
/// connect as the tenant API login (D6.5).
/// </summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class DatabaseLoginByHostTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly string _tenantHost = $"l-{Guid.NewGuid():N}.demo.localhost";

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        var tenant = await TenantRows.AddPlacedTenantAsync(sql, "login");
        await TenantRows.AddHostAsync(sql, tenant, _tenantHost);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task The_admin_host_connects_as_the_platform_login()
    {
        (await LoginAsync("admin.demo.localhost", "/api/platform/test/login")).ShouldBe(SqlServerFixture.LoginName(DbLogin.PlatformApi));
    }

    [Fact]
    public async Task A_tenant_host_connects_as_the_tenant_login()
    {
        (await LoginAsync(_tenantHost, "/api/backoffice/test/login")).ShouldBe(SqlServerFixture.LoginName(DbLogin.TenantApi));
    }

    private async Task<string> LoginAsync(string host, string path)
    {
        using var client = sql.Api.CreateClient(new() { BaseAddress = new Uri($"https://{host}") });
        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<string>(TestContext.Current.CancellationToken))!;
    }
}
