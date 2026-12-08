using Demo.Data;
using Demo.IntegrationTests.Auth;
using Demo.Jobs;
using Demo.Platform.Identity;
using Demo.Platform.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Demo.IntegrationTests.Sql;

/// <summary>The session table: under row-level security, revoked by update, and cleared by the worker's job.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class UserSessionTableTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const int PermissionDenied = 229;

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero));
    private Guid _tenantA;
    private Guid _tenantB;

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenantA = await TenantRows.AddPlacedTenantAsync(sql, "sessions-table-a");
        _tenantB = await TenantRows.AddPlacedTenantAsync(sql, "sessions-table-b");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task The_session_table_is_under_row_level_security()
    {
        await using var connection = await sql.OpenAsync();
        await using var command = new SqlCommand("""
            SELECT COUNT(*) FROM sys.security_predicates
            WHERE target_object_id = OBJECT_ID(N'ops.UserSession')
            """, connection);

        ((int)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!).ShouldBe(3);
    }

    [Fact]
    public async Task The_tenant_api_sees_only_its_tenants_sessions_and_cannot_delete_them()
    {
        await AddSessionAsync(_tenantA);
        await AddSessionAsync(_tenantB);
        await using var connection = await sql.OpenAsync(DbLogin.TenantApi);
        await using (var context = new SqlCommand(
            "EXEC sys.sp_set_session_context @key = N'TenantId', @value = @tenant, @read_only = 1;", connection))
        {
            context.Parameters.AddWithValue("@tenant", _tenantA);
            await context.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        await using var count = new SqlCommand("SELECT COUNT(*) FROM ops.UserSession", connection);
        await using var delete = new SqlCommand("DELETE FROM ops.UserSession", connection);

        ((int)(await count.ExecuteScalarAsync(TestContext.Current.CancellationToken))!).ShouldBe(1);
        (await Should.ThrowAsync<SqlException>(() => delete.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)))
            .Number.ShouldBe(PermissionDenied);
    }

    [Fact]
    public async Task The_cleanup_job_deletes_every_tenants_sessions_that_ended_more_than_a_day_ago()
    {
        var now = _time.GetUtcNow().UtcDateTime;
        var keptLiveA = await AddSessionAsync(_tenantA);
        var keptRecentlyRevokedB = await AddSessionAsync(_tenantB, revokedAt: now - TimeSpan.FromHours(23));
        await AddSessionAsync(_tenantA, revokedAt: now - TimeSpan.FromHours(25));
        await AddSessionAsync(_tenantB, expiresAt: now - TimeSpan.FromHours(25));
        var keptRecentlyExpiredA = await AddSessionAsync(_tenantA, expiresAt: now - TimeSpan.FromHours(1));
        await AddSessionAsync(_tenantB, lastSeenAt: now - TimeSpan.FromHours(12) - TimeSpan.FromHours(26));
        var keptRecentlyIdleB = await AddSessionAsync(_tenantB, lastSeenAt: now - TimeSpan.FromHours(13));

        await using (var services = sql.CreateServices(_time, login: DbLogin.Jobs))
        await using (var scope = services.CreateAsyncScope())
        {
            var job = new ExpiredSessionsJob(
                scope.ServiceProvider.GetRequiredService<DemoDbContext>(), _time, NullLogger<ExpiredSessionsJob>.Instance);
            await job.RunAsync(TestContext.Current.CancellationToken);
        }

        (await SignInRows.SessionRowsAsync(sql)).Select(row => row.Id)
            .ShouldBe([keptLiveA, keptRecentlyRevokedB, keptRecentlyExpiredA, keptRecentlyIdleB], ignoreOrder: true);
    }

    private async Task<Guid> AddSessionAsync(
        Guid tenantId, DateTime? revokedAt = null, DateTime? expiresAt = null, DateTime? lastSeenAt = null)
    {
        var userId = await SignInRows.AddAccountAsync(sql, SignInRows.NewEmail("row"), password: null);
        var membershipId = await SignInRows.AddMemberAsync(sql, tenantId, userId);
        var now = _time.GetUtcNow().UtcDateTime;
        await using var services = sql.CreateServices(_time, login: DbLogin.Jobs);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<DemoDbContext>();
        var session = new UserSession
        {
            MembershipId = membershipId,
            Device = "Firefox on Linux",
            CreatedAtUtc = now - TimeSpan.FromDays(3),
            LastSeenAtUtc = lastSeenAt ?? now - TimeSpan.FromMinutes(1),
            ExpiresAtUtc = expiresAt ?? now + TimeSpan.FromDays(4),
            RevokedAtUtc = revokedAt,
        };
        db.UserSessions.Add(session);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return session.Id;
    }
}
