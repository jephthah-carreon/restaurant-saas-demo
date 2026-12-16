using Demo.Data;
using Demo.Platform.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.IntegrationTests.Sql;

/// <summary>The tenant settings table: one row per tenant, under row-level security, settings off until changed.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class TenantSettingsTableTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const int UniqueIndexViolation = 2601;

    private Guid _tenantA;
    private Guid _tenantB;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenantA = await TenantRows.AddPlacedTenantAsync(sql, "settings-a");
        _tenantB = await TenantRows.AddPlacedTenantAsync(sql, "settings-b");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task The_settings_table_is_under_row_level_security()
    {
        await using var connection = await sql.OpenAsync();
        await using var command = new SqlCommand("""
            SELECT COUNT(*) FROM sys.security_predicates
            WHERE target_object_id = OBJECT_ID(N'app.TenantSettings')
            """, connection);

        ((int)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!).ShouldBe(3);
    }

    [Fact]
    public async Task The_tenant_api_sees_only_its_own_tenants_settings()
    {
        await AddSettingsAsync(_tenantA, requireStaffMfa: true);
        await AddSettingsAsync(_tenantB, requireStaffMfa: false);

        var seen = await InTenantAsync(_tenantB, db => db.TenantSettings.AsNoTracking().ToListAsync(TestContext.Current.CancellationToken));

        seen.ShouldHaveSingleItem().TenantId.ShouldBe(_tenantB);
        seen[0].RequireStaffMfa.ShouldBeFalse();
    }

    [Fact]
    public async Task A_tenant_has_at_most_one_settings_row()
    {
        await AddSettingsAsync(_tenantA, requireStaffMfa: false);

        var error = await Should.ThrowAsync<DbUpdateException>(() => AddSettingsAsync(_tenantA, requireStaffMfa: true));

        error.InnerException.ShouldBeOfType<SqlException>().Number.ShouldBe(UniqueIndexViolation);
    }

    [Fact]
    public async Task Requiring_mfa_for_staff_is_off_unless_set()
    {
        await using var connection = await sql.OpenAsync();
        await using var command = new SqlCommand("""
            EXEC sys.sp_set_session_context @key = N'TenantId', @value = @tenant;
            INSERT INTO app.TenantSettings (Id, TenantId, CreatedAtUtc, UpdatedAtUtc)
            VALUES (NEWID(), @tenant, SYSUTCDATETIME(), SYSUTCDATETIME());
            SELECT RequireStaffMfa FROM app.TenantSettings WHERE TenantId = @tenant;
            """, connection);
        command.Parameters.AddWithValue("@tenant", _tenantA);

        ((bool)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!).ShouldBeFalse();
    }

    private Task<int> AddSettingsAsync(Guid tenantId, bool requireStaffMfa) =>
        InTenantAsync(tenantId, async db =>
        {
            db.TenantSettings.Add(new TenantSettings { RequireStaffMfa = requireStaffMfa });
            return await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

    private async Task<T> InTenantAsync<T>(Guid tenantId, Func<DemoDbContext, Task<T>> work)
    {
        await using var services = sql.CreateServices(TimeProvider.System, login: DbLogin.TenantApi);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        return await work(scope.ServiceProvider.GetRequiredService<DemoDbContext>());
    }
}
