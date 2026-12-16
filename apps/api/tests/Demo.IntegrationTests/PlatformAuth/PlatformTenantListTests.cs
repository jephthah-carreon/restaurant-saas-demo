using System.Net;
using System.Text.Json;
using Demo.Data;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.PlatformAuth;

/// <summary>Platform staff see every tenant, read across tenants as the platform database login (D6.5).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class PlatformTenantListTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly string _password = SignInRows.NewPassword();
    private string _email = string.Empty;
    private string _key = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _email = SignInRows.NewEmail("staff");
        var userId = await PlatformRows.AddStaffAsync(sql, _email, _password);
        (_key, _) = await PlatformRows.AddMfaAsync(sql, userId);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Every_tenant_is_listed_by_name_with_its_live_store_count()
    {
        var zulu = await TenantRows.AddPlacedTenantAsync(sql, "zulu");
        var alpha = await TenantRows.AddPlacedTenantAsync(sql, "alpha");
        await TenantRows.AddStoreAsync(sql, zulu, "z1");
        await TenantRows.AddStoreAsync(sql, zulu, "z2");
        await TenantRows.AddStoreAsync(sql, alpha, "a1");
        await TenantRows.AddStoreAsync(sql, alpha, "a-old");
        await ArchiveStoreAsync(alpha, "a-old");
        using var browser = PlatformRows.Browser(sql.Api);
        await PlatformRows.SignedInAsync(browser, _email, _password, SignInRows.CodeFor(_key, DateTimeOffset.UtcNow));

        using var response = await browser.GetAsync("/api/platform/tenants", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var tenants = body.RootElement.GetProperty("tenants").EnumerateArray()
            .Select(tenant => (
                Id: tenant.GetProperty("id").GetGuid(),
                Slug: tenant.GetProperty("slug").GetString(),
                Status: tenant.GetProperty("status").GetString(),
                Stores: tenant.GetProperty("storeCount").GetInt32()))
            .ToList();
        tenants.ShouldBe([(alpha, "alpha", "active", 1), (zulu, "zulu", "active", 2)]);
    }

    private async Task ArchiveStoreAsync(Guid tenantId, string slug)
    {
        await using var services = sql.CreateServices(TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var store = await db.Stores.SingleAsync(row => row.Slug == slug, TestContext.Current.CancellationToken);
        store.ArchivedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }
}
