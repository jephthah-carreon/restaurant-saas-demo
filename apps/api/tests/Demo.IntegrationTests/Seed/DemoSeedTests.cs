using Demo.Data;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Audit;
using Demo.Platform.Identity;
using Demo.Platform.Tenancy;
using Demo.Seed;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Seed;

/// <summary>The demo's own tenants, stores, personas and test accounts (D1.7a, D2.1, D7.2).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class DemoSeedTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string BaseDomain = "demo.localhost";
    private readonly string _ownerPassword = $"Aa1!{Guid.NewGuid():N}";
    private readonly string _adminPassword = $"Aa1!{Guid.NewGuid():N}";

    public async ValueTask InitializeAsync() => await sql.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task The_seed_adds_the_US_and_AU_tenants_with_their_hosts_and_stores()
    {
        await SeedAsync();

        await using var services = Services(DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var tenants = await db.Tenants.AsNoTracking().OrderBy(tenant => tenant.Slug).ToListAsync(Ct);
        var hosts = await db.TenantHosts.AsNoTracking().ToListAsync(Ct);
        var placements = await db.TenantPlacements.AsNoTracking().ToListAsync(Ct);
        var stores = await db.Stores.IgnoreTenantFilter().AsNoTracking().ToListAsync(Ct);

        tenants.Select(tenant => (tenant.Slug, tenant.Name, tenant.Market, tenant.Currency, tenant.IsSeeded)).ShouldBe([
            ("harbor-grill", "Harbor Grill", Market.US, "USD", true),
            ("sunrise", "Sunrise Noodle Bar", Market.AU, "AUD", true)]);
        hosts.Select(host => (Tenant: tenants.Single(tenant => tenant.Id == host.TenantId).Slug, host.Host, host.IsPrimary))
            .ShouldBe([("harbor-grill", "harbor-grill.demo.localhost", true), ("sunrise", "sunrise.demo.localhost", true)], ignoreOrder: true);
        placements.Select(placement => placement.TenantId).ShouldBe(tenants.Select(tenant => tenant.Id), ignoreOrder: true);
        stores.Select(store => (Tenant: tenants.Single(tenant => tenant.Id == store.TenantId).Slug, store.Slug, store.TimeZone)).ShouldBe([
            ("harbor-grill", "chicago", "America/Chicago"),
            ("harbor-grill", "austin", "America/Chicago"),
            ("sunrise", "sydney", "Australia/Sydney")], ignoreOrder: true);
    }

    [Fact]
    public async Task Personas_are_demo_accounts_without_a_password_in_their_roles()
    {
        await SeedAsync();

        var members = await MembersAsync();

        members.Where(member => member.IsDemoPersona).Select(member => (member.Tenant, member.Email, member.Role, member.DisplayName)).ShouldBe([
            ("harbor-grill", "owner@harbor-grill.example.test", "Owner", "Mia Chen"),
            ("harbor-grill", "manager@harbor-grill.example.test", "Manager", "Diego Ramirez"),
            ("harbor-grill", "reports@harbor-grill.example.test", "Reports", "Priya Patel"),
            ("harbor-grill", "auditor@harbor-grill.example.test", "Auditor", "Sam Okafor"),
            ("sunrise", "owner@sunrise.example.test", "Owner", "Olivia Nguyen")], ignoreOrder: true);
        members.Where(member => member.IsDemoPersona).ShouldAllBe(member => !member.HasPassword && member.EmailConfirmed && member.AllStores);
    }

    [Fact]
    public async Task The_test_accounts_sign_in_with_the_configured_passwords_and_are_not_personas()
    {
        await SeedAsync();

        await using var services = Services();
        await using var scope = services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var owner = await users.FindByEmailAsync(DemoSeedData.UsOwnerEmail);
        var members = await MembersAsync();
        await using var platformServices = Services(DbLogin.PlatformApi);
        await using var platformScope = platformServices.CreateAsyncScope();
        var staff = platformScope.ServiceProvider.GetRequiredService<UserManager<PlatformUser>>();
        var admin = await staff.FindByEmailAsync(DemoSeedData.PlatformAdminEmail);

        owner.ShouldNotBeNull();
        owner.IsDemoPersona.ShouldBeFalse();
        (await users.CheckPasswordAsync(owner, _ownerPassword)).ShouldBeTrue();
        members.ShouldContain(member => member.Email == DemoSeedData.UsOwnerEmail && member.Tenant == "harbor-grill" && member.Role == "Owner");
        admin.ShouldNotBeNull();
        (await staff.CheckPasswordAsync(admin, _adminPassword)).ShouldBeTrue();
    }

    [Fact]
    public async Task A_test_account_without_a_configured_password_is_skipped()
    {
        await SeedAsync(ownerPassword: null, adminPassword: null);

        var members = await MembersAsync();
        await using var connection = await sql.OpenAsync();
        await using var command = new Microsoft.Data.SqlClient.SqlCommand("SELECT COUNT(*) FROM [platform].PlatformUser", connection);

        members.ShouldNotContain(member => member.Email == DemoSeedData.UsOwnerEmail);
        members.Count(member => member.IsDemoPersona).ShouldBe(5);
        ((int)(await command.ExecuteScalarAsync(Ct))!).ShouldBe(0);
    }

    [Fact]
    public async Task Running_the_seed_again_adds_nothing_and_keeps_changes()
    {
        await SeedAsync();
        await RenameTenantAsync("harbor-grill", "Harbor Grill (edited)");

        await SeedAsync();

        await using var services = Services(DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        (await db.Tenants.CountAsync(Ct)).ShouldBe(2);
        (await db.TenantHosts.CountAsync(Ct)).ShouldBe(2);
        (await db.Stores.IgnoreTenantFilter().CountAsync(Ct)).ShouldBe(3);
        (await db.Tenants.SingleAsync(tenant => tenant.Slug == "harbor-grill", Ct)).Name.ShouldBe("Harbor Grill (edited)");
        (await MembersAsync()).Count.ShouldBe(6);
    }

    [Fact]
    public void Seed_slugs_stay_clear_of_the_smoke_tenants()
    {
        DemoSeedData.Tenants.Select(tenant => tenant.Slug).ShouldNotContain("smoke-a");
        DemoSeedData.Tenants.Select(tenant => tenant.Slug).ShouldNotContain("smoke-b");
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task SeedAsync() => await SeedAsync(_ownerPassword, _adminPassword);

    private async Task SeedAsync(string? ownerPassword, string? adminPassword)
    {
        await using var services = Services(settings:
        [
            new("Seed:BaseDomain", BaseDomain),
            new("Seed:UsOwnerPassword", ownerPassword),
            new("Seed:PlatformAdminPassword", adminPassword),
        ]);
        await services.GetRequiredService<DemoSeeder>().RunAsync(Ct);
    }

    private ServiceProvider Services(DbLogin login = DbLogin.TenantApi, KeyValuePair<string, string?>[]? settings = null) =>
        sql.CreateServices(TimeProvider.System, services =>
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection([
                    new("ConnectionStrings:Demo", sql.ConnectionStringFor(login)),
                    new("ConnectionStrings:DemoPlatform", sql.ConnectionStringFor(DbLogin.PlatformApi)),
                    .. TestSigningKeys.Settings,
                    .. settings ?? []])
                .Build();
            services.AddSingleton<IConfiguration>(configuration);
            services.AddScoped<AuditContextHolder>();
            services.AddDemoSeed(configuration);
        }, login);

    private async Task<List<Member>> MembersAsync()
    {
        await using var connection = await sql.OpenAsync(DbLogin.PlatformApi);
        await using var command = new Microsoft.Data.SqlClient.SqlCommand("""
            SELECT t.Slug, u.Email, r.Name, m.DisplayName, u.IsDemoPersona, CAST(CASE WHEN u.PasswordHash IS NULL THEN 0 ELSE 1 END AS bit),
                   u.EmailConfirmed, m.AllStores
            FROM app.Membership AS m
            JOIN [identity].[User] AS u ON u.Id = m.UserId
            JOIN app.Role AS r ON r.TenantId = m.TenantId AND r.Id = m.RoleId
            JOIN platform.Tenant AS t ON t.Id = m.TenantId
            """, connection);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        var members = new List<Member>();
        while (await reader.ReadAsync(Ct))
        {
            members.Add(new Member(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
                reader.GetBoolean(4), reader.GetBoolean(5), reader.GetBoolean(6), reader.GetBoolean(7)));
        }

        return members;
    }

    private async Task RenameTenantAsync(string slug, string name)
    {
        await using var services = Services(DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var tenant = await db.Tenants.SingleAsync(row => row.Slug == slug, Ct);
        tenant.Name = name;
        await db.SaveChangesAsync(Ct);
    }

    private sealed record Member(
        string Tenant, string Email, string Role, string DisplayName, bool IsDemoPersona, bool HasPassword, bool EmailConfirmed, bool AllStores);
}
