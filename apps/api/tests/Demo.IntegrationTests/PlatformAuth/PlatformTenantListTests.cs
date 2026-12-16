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
    private const string TenantsPath = "/api/platform/tenants";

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

        using var response = await browser.GetAsync(TenantsPath, TestContext.Current.CancellationToken);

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

    [Fact]
    public async Task Without_a_platform_session_the_list_needs_sign_in()
    {
        using var browser = PlatformRows.Browser(sql.Api);

        using var response = await browser.GetAsync(TenantsPath, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_tenant_session_cookie_sent_to_the_admin_host_is_not_a_platform_session()
    {
        var tenantId = await TenantRows.AddPlacedTenantAsync(sql, "cafe");
        var tenantHost = $"t-{Guid.NewGuid():N}.demo.localhost";
        await TenantRows.AddHostAsync(sql, tenantId, tenantHost);
        var email = SignInRows.NewEmail("owner");
        var password = SignInRows.NewPassword();
        await SignInRows.AddOwnerAsync(sql, tenantId, await SignInRows.AddAccountAsync(sql, email, password));
        using var tenantBrowser = SignInRows.Browser(sql.Api, tenantHost);
        using var signIn = await SignInRows.SignInAsync(tenantBrowser, email, password);
        signIn.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var admin = sql.Api.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { BaseAddress = new Uri($"https://{PlatformRows.AdminHost}") });
        using var request = new HttpRequestMessage(HttpMethod.Get, TenantsPath);
        request.Headers.Add("Cookie", SignInRows.SessionCookie(signIn));

        using var response = await admin.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task The_list_is_not_served_on_a_tenant_host()
    {
        var tenantId = await TenantRows.AddPlacedTenantAsync(sql, "bistro");
        var tenantHost = $"t-{Guid.NewGuid():N}.demo.localhost";
        await TenantRows.AddHostAsync(sql, tenantId, tenantHost);
        using var browser = SignInRows.Browser(sql.Api, tenantHost);

        using var response = await browser.GetAsync(TenantsPath, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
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
