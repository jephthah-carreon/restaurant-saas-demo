using Demo.Data;
using Demo.IntegrationTests.Sql;
using Demo.Platform.Audit;
using Demo.Platform.Identity;
using Demo.Platform.Tenancy;
using Demo.Seed;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Seed;

/// <summary>The demo's own tenants, stores, personas and test accounts (D1.7a, D2.1, D7.2).</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class DemoSeedTests(SqlServerFixture sql) : IAsyncLifetime
{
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
        placements.Select(placement => (placement.TenantId, placement.DatabaseKey, placement.Region))
            .ShouldBe(tenants.Select(tenant => (tenant.Id, "main", "local")), ignoreOrder: true);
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

        members.Where(member => member.IsDemoPersona).Select(member => (member.Tenant, member.Email, member.Role, member.DisplayName, member.DemoPersonaKey)).ShouldBe([
            ("harbor-grill", "owner@harbor-grill.example.test", "Owner", "Mia Chen", "owner"),
            ("harbor-grill", "manager@harbor-grill.example.test", "Manager", "Diego Ramirez", "manager"),
            ("harbor-grill", "reports@harbor-grill.example.test", "Reports", "Priya Patel", "reports"),
            ("harbor-grill", "auditor@harbor-grill.example.test", "Auditor", "Sam Okafor", "auditor"),
            ("sunrise", "owner@sunrise.example.test", "Owner", "Olivia Nguyen", "owner")], ignoreOrder: true);
        members.Where(member => !member.IsDemoPersona).ShouldAllBe(member => member.DemoPersonaKey == null);
        members.Where(member => member.IsDemoPersona).ShouldAllBe(member => !member.HasPassword && member.EmailConfirmed);
    }

    [Fact]
    public async Task Every_store_has_hours_and_a_rerun_keeps_a_visitors_change()
    {
        await SeedAsync();
        await using var connection = await sql.OpenAsync(DbLogin.Migrator);
        await using var change = new Microsoft.Data.SqlClient.SqlCommand("""
            DELETE p FROM app.StoreOpeningPeriod AS p JOIN app.Store AS s ON s.TenantId = p.TenantId AND s.Id = p.StoreId
            WHERE s.Slug = 'austin' AND p.Day <> 'Sunday'
            """, connection);
        await change.ExecuteNonQueryAsync(Ct);

        await SeedAsync();

        await using var command = new Microsoft.Data.SqlClient.SqlCommand("""
            SELECT STRING_AGG(CONCAT(x.Slug, ' ', x.Periods), ', ') WITHIN GROUP (ORDER BY x.Slug)
            FROM (SELECT s.Slug, COUNT(*) AS Periods FROM app.StoreOpeningPeriod AS p
                  JOIN app.Store AS s ON s.TenantId = p.TenantId AND s.Id = p.StoreId GROUP BY s.Slug) AS x
            """, connection);
        (await command.ExecuteScalarAsync(Ct)).ShouldBe("austin 1, chicago 7, sydney 10");
    }

    [Fact]
    public async Task Every_store_has_tables_and_a_rerun_does_not_bring_archived_ones_back()
    {
        await SeedAsync();
        await using (var connection = await sql.OpenAsync(DbLogin.Migrator))
        {
            await using var archive = new Microsoft.Data.SqlClient.SqlCommand("""
                UPDATE t SET ArchivedAtUtc = SYSUTCDATETIME()
                FROM app.StoreTable AS t JOIN app.Store AS s ON s.TenantId = t.TenantId AND s.Id = t.StoreId
                WHERE s.Slug = 'austin'
                """, connection);
            (await archive.ExecuteNonQueryAsync(Ct)).ShouldBe(4);
        }

        await SeedAsync();

        await using var services = Services(DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var tables = await db.StoreTables.IgnoreTenantFilter()
            .Join(db.Stores.IgnoreTenantFilter(), table => table.StoreId, store => store.Id, (table, store) => new { store.Slug, table.Name })
            .ToListAsync(Ct);
        tables.Select(table => (table.Slug, table.Name)).ShouldBe([
            ("chicago", "1"), ("chicago", "2"), ("chicago", "3"), ("chicago", "4"),
            ("sydney", "1"), ("sydney", "2"), ("sydney", "3"), ("sydney", "4")], ignoreOrder: true);
    }

    [Fact]
    public async Task Each_restaurant_has_a_promo_code_and_a_rerun_does_not_bring_an_archived_one_back()
    {
        await SeedAsync();
        await using var connection = await sql.OpenAsync(DbLogin.Migrator);
        await using var command = new Microsoft.Data.SqlClient.SqlCommand("""
            SELECT STRING_AGG(CONCAT(t.Slug, ' ', p.Code, ' ', p.[Percent], ' ', p.AmountMinor, ' ', p.MinimumMinor, ' ', p.CreatedBy), ', ')
                WITHIN GROUP (ORDER BY t.Slug)
            FROM app.PromoCode AS p JOIN platform.Tenant AS t ON t.Id = p.TenantId WHERE p.ArchivedAtUtc IS NULL
            """, connection);
        (await command.ExecuteScalarAsync(Ct)).ShouldBe("harbor-grill WELCOME10 10   , sunrise NOODLES5  500 3000 ");
        await using var archive = new Microsoft.Data.SqlClient.SqlCommand("UPDATE app.PromoCode SET ArchivedAtUtc = SYSUTCDATETIME() WHERE Code = 'WELCOME10'", connection);
        (await archive.ExecuteNonQueryAsync(Ct)).ShouldBe(1);

        await SeedAsync();

        (await command.ExecuteScalarAsync(Ct)).ShouldBe("sunrise NOODLES5  500 3000 ");
    }

    [Fact]
    public async Task Us_stores_offer_tips_every_store_charges_for_delivery_and_a_rerun_keeps_a_change()
    {
        await SeedAsync();
        await using var connection = await sql.OpenAsync(DbLogin.Migrator);
        await using var change = new Microsoft.Data.SqlClient.SqlCommand("""
            UPDATE p SET DeliveryFeeMinor = 750 FROM app.StorePaymentSettings AS p
            JOIN app.Store AS s ON s.TenantId = p.TenantId AND s.Id = p.StoreId WHERE s.Slug = 'austin'
            """, connection);
        await change.ExecuteNonQueryAsync(Ct);

        await SeedAsync();

        await using var command = new Microsoft.Data.SqlClient.SqlCommand("""
            SELECT STRING_AGG(CONCAT(s.Slug, ' ', p.TipsEnabled, ' ', p.DeliveryFeeMinor), ', ') WITHIN GROUP (ORDER BY s.Slug)
            FROM app.StorePaymentSettings AS p JOIN app.Store AS s ON s.TenantId = p.TenantId AND s.Id = p.StoreId
            """, connection);
        (await command.ExecuteScalarAsync(Ct)).ShouldBe("austin 1 750, chicago 1 499, sydney 0 700");
    }

    [Fact]
    public async Task Every_store_delivers_and_takes_table_orders_and_a_rerun_keeps_a_change()
    {
        await SeedAsync();
        await using var connection = await sql.OpenAsync(DbLogin.Migrator);
        await using var change = new Microsoft.Data.SqlClient.SqlCommand("""
            UPDATE o SET WebDelivery = 0 FROM app.StoreOrderingSettings AS o
            JOIN app.Store AS s ON s.TenantId = o.TenantId AND s.Id = o.StoreId WHERE s.Slug = 'austin'
            """, connection);
        await change.ExecuteNonQueryAsync(Ct);

        await SeedAsync();

        await using var command = new Microsoft.Data.SqlClient.SqlCommand("""
            SELECT STRING_AGG(CONCAT(s.Slug, ' ', o.WebPickup, ' ', o.WebDelivery, ' ', o.WebTable), ', ') WITHIN GROUP (ORDER BY s.Slug)
            FROM app.StoreOrderingSettings AS o JOIN app.Store AS s ON s.TenantId = o.TenantId AND s.Id = o.StoreId
            """, connection);
        (await command.ExecuteScalarAsync(Ct)).ShouldBe("austin 1 0 1, chicago 1 1 1, sydney 1 1 1");
    }

    [Fact]
    public async Task The_us_manager_works_only_in_chicago_and_everyone_else_in_every_store()
    {
        await SeedAsync();
        await SeedAsync();

        (await MembersAsync()).Where(member => !member.AllStores).Select(member => member.Email).ShouldBe(["manager@harbor-grill.example.test"]);
        await using var connection = await sql.OpenAsync(DbLogin.Migrator);
        await using var command = new Microsoft.Data.SqlClient.SqlCommand("""
            SELECT STRING_AGG(CONCAT(m.DisplayName, ': ', s.Slug), ', ')
            FROM app.MembershipStore AS ms
            JOIN app.Membership AS m ON m.TenantId = ms.TenantId AND m.Id = ms.MembershipId
            JOIN app.Store AS s ON s.TenantId = ms.TenantId AND s.Id = ms.StoreId
            """, connection);
        (await command.ExecuteScalarAsync(Ct)).ShouldBe("Diego Ramirez: chicago");
    }

    [Fact]
    public async Task A_manager_whose_store_is_archived_is_left_out_and_the_rest_is_still_seeded()
    {
        await SeedAsync();
        await using var connection = await sql.OpenAsync(DbLogin.Migrator);
        await using var command = new Microsoft.Data.SqlClient.SqlCommand("""
            DELETE app.MembershipStore;
            DELETE app.Membership WHERE DisplayName IN ('Diego Ramirez', 'Olivia Nguyen');
            UPDATE app.Store SET ArchivedAtUtc = SYSUTCDATETIME() WHERE Slug = 'chicago';
            """, connection);
        await command.ExecuteNonQueryAsync(Ct);

        await SeedAsync();

        var names = (await MembersAsync()).Select(member => member.DisplayName).ToList();
        names.ShouldNotContain("Diego Ramirez");
        names.ShouldContain("Olivia Nguyen");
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
    public async Task Archived_stores_and_members_stay_archived_on_a_rerun()
    {
        await SeedAsync();
        var tenantId = await TenantIdAsync("harbor-grill");
        await ArchiveAsync(tenantId, db => db.Stores.SingleAsync(store => store.Slug == "austin", Ct), store => store.ArchivedAtUtc = DateTime.UtcNow);
        await ArchiveAsync(tenantId, db => db.Memberships.SingleAsync(member => member.DisplayName == "Diego Ramirez", Ct),
            member => member.ArchivedAtUtc = DateTime.UtcNow);

        await SeedAsync();

        await using var services = Services(DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var stores = await db.Stores.IgnoreTenantFilter().IncludeArchived().Where(store => store.TenantId == tenantId).ToListAsync(Ct);
        var members = await db.Memberships.IgnoreTenantFilter().IncludeArchived().Where(member => member.TenantId == tenantId).ToListAsync(Ct);
        stores.Count.ShouldBe(2);
        stores.Single(store => store.Slug == "austin").ArchivedAtUtc.ShouldNotBeNull();
        members.Count(member => member.DisplayName == "Diego Ramirez").ShouldBe(1);
        members.Single(member => member.DisplayName == "Diego Ramirez").ArchivedAtUtc.ShouldNotBeNull();
    }

    [Fact]
    public async Task An_account_left_without_its_membership_gets_it_on_the_next_run()
    {
        await AddAccountAsync("owner@sunrise.example.test", password: null);

        await SeedAsync();

        (await MembersAsync()).ShouldContain(member => member.Email == "owner@sunrise.example.test" && member.Role == "Owner");
    }

    [Fact]
    public async Task An_existing_account_of_the_other_kind_is_left_alone()
    {
        await AddAccountAsync("owner@sunrise.example.test", SignInPassword);

        await SeedAsync();

        (await MembersAsync()).ShouldNotContain(member => member.Email == "owner@sunrise.example.test");
    }

    [Fact]
    public async Task A_tenant_with_a_seed_slug_that_is_not_the_demo_own_is_left_alone()
    {
        var tenantId = await TenantRows.AddPlacedTenantAsync(sql, "sunrise");

        await SeedAsync();

        (await MembersAsync()).ShouldNotContain(member => member.Tenant == "sunrise");
        await using var services = Services(DbLogin.PlatformApi);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        (await db.TenantHosts.AnyAsync(host => host.TenantId == tenantId, Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task A_rerun_gives_persona_keys_to_memberships_seeded_without_them()
    {
        await SeedAsync();
        var tenantId = await TenantIdAsync("harbor-grill");
        await ArchiveAsync(tenantId, db => db.Memberships.Where(member => member.DemoPersonaKey != null).ToListAsync(Ct),
            members => members.ForEach(member => member.DemoPersonaKey = null));

        await SeedAsync();

        (await MembersAsync()).Where(member => member.Tenant == "harbor-grill" && member.IsDemoPersona)
            .Select(member => (member.Email, member.DemoPersonaKey)).OrderBy(member => member.Email).ShouldBe([
                ("auditor@harbor-grill.example.test", "auditor"),
                ("manager@harbor-grill.example.test", "manager"),
                ("owner@harbor-grill.example.test", "owner"),
                ("reports@harbor-grill.example.test", "reports")]);
    }

    [Fact]
    public async Task Seed_slugs_stay_clear_of_the_smoke_tenants()
    {
        var fixture = await File.ReadAllTextAsync(SqlServerFixture.RepositoryFile("e2e/fixtures/smoke-tenants.sql"), Ct);

        fixture.ShouldContain("N'smoke-a'");
        fixture.ShouldContain("N'smoke-b'");
        DemoSeedData.Tenants.ShouldAllBe(tenant => !fixture.Contains($"N'{tenant.Slug}'"));
    }

    [Fact]
    public void Test_accounts_never_match_a_persona_email()
    {
        var personaEmails = DemoSeedData.Tenants.SelectMany(tenant => tenant.Personas.Select(tenant.PersonaEmail)).ToList();

        DemoSeedData.Tenants.ShouldAllBe(tenant => !DemoSeedData.UsOwnerEmail.EndsWith($"@{tenant.Slug}.example.test", StringComparison.Ordinal));
        personaEmails.ShouldNotContain(DemoSeedData.PlatformAdminEmail);
    }

    private static string SignInPassword => $"Aa1!{Guid.NewGuid():N}";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task AddAccountAsync(string email, string? password)
    {
        await using var services = Services();
        await using var scope = services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var user = new User { UserName = email, Email = email, IsDemoPersona = password is null };
        (password is null ? await users.CreateAsync(user) : await users.CreateAsync(user, password)).Succeeded.ShouldBeTrue();
    }

    private Task<Guid> TenantIdAsync(string slug) => SeedRows.TenantIdAsync(sql, slug);

    private async Task ArchiveAsync<T>(Guid tenantId, Func<DemoDbContext, Task<T>> find, Action<T> archive)
    {
        await using var services = Services();
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<AuditContextHolder>().Use(AuditContext.System("test"));
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        archive(await find(db));
        await db.SaveChangesAsync(Ct);
    }

    private async Task SeedAsync() => await SeedAsync(_ownerPassword, _adminPassword);

    private async Task SeedAsync(string? ownerPassword, string? adminPassword) => await SeedRows.SeedAsync(sql, ownerPassword, adminPassword);

    private ServiceProvider Services(DbLogin login = DbLogin.TenantApi) => SeedRows.Services(sql, login);

    private async Task<List<Member>> MembersAsync()
    {
        // The migrations login, since the platform login can't read password hashes.
        await using var connection = await sql.OpenAsync(DbLogin.Migrator);
        await using var command = new Microsoft.Data.SqlClient.SqlCommand("""
            SELECT t.Slug, u.Email, r.Name, m.DisplayName, u.IsDemoPersona, CAST(CASE WHEN u.PasswordHash IS NULL THEN 0 ELSE 1 END AS bit),
                   u.EmailConfirmed, m.AllStores, m.DemoPersonaKey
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
                reader.GetBoolean(4), reader.GetBoolean(5), reader.GetBoolean(6), reader.GetBoolean(7),
                reader.IsDBNull(8) ? null : reader.GetString(8)));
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
        string Tenant, string Email, string Role, string DisplayName, bool IsDemoPersona, bool HasPassword, bool EmailConfirmed, bool AllStores,
        string? DemoPersonaKey);
}
