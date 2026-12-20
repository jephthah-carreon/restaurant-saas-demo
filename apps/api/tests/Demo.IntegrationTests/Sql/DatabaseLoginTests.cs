using Microsoft.Data.SqlClient;

namespace Demo.IntegrationTests.Sql;

/// <summary>The four logins from <c>db/provision.sql</c> and what each may change.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class DatabaseLoginTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const int PermissionDenied = 229;
    private const int CreateTableDenied = 262;
    private const int AlterTableDenied = 1088;
    private const int MissingOrDenied = 3701;
    private const int RoleChangeDenied = 15151;
    private const int PolicyChangeDenied = 33268;

    public async ValueTask InitializeAsync() => await sql.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData(DbLogin.TenantApi, "app_tenant_api")]
    [InlineData(DbLogin.PlatformApi, "app_platform_api,rls_cross_tenant")]
    [InlineData(DbLogin.Jobs, "app_jobs,rls_cross_tenant")]
    [InlineData(DbLogin.Migrator, "db_owner,rls_cross_tenant")]
    public async Task Each_login_connects_as_its_own_user_in_only_its_roles(DbLogin login, string roles)
    {
        await using var connection = await sql.OpenAsync(login);

        (await ScalarAsync(connection, "SELECT USER_NAME()")).ShouldBe(SqlServerFixture.LoginName(login));
        (await ScalarAsync(connection, """
            SELECT STRING_AGG(role.name, ',') WITHIN GROUP (ORDER BY role.name)
            FROM sys.database_role_members AS link
            JOIN sys.database_principals AS role ON role.principal_id = link.role_principal_id
            WHERE link.member_principal_id = DATABASE_PRINCIPAL_ID()
            """)).ShouldBe(roles);
    }

    [Theory]
    [InlineData(DbLogin.TenantApi)]
    [InlineData(DbLogin.PlatformApi)]
    [InlineData(DbLogin.Jobs)]
    public async Task The_app_logins_cannot_change_the_schema(DbLogin login)
    {
        await using var connection = await sql.OpenAsync(login);

        (await NumberOfAsync(connection, "CREATE TABLE app.SchemaProbe (Id int NOT NULL)")).ShouldBe(CreateTableDenied);
        (await NumberOfAsync(connection, "ALTER TABLE app.Store ADD Probe int NULL")).ShouldBe(AlterTableDenied);
        (await NumberOfAsync(connection, "DROP TABLE app.Store")).ShouldBe(MissingOrDenied);
    }

    [Theory]
    [InlineData(DbLogin.TenantApi)]
    [InlineData(DbLogin.PlatformApi)]
    [InlineData(DbLogin.Jobs)]
    public async Task The_app_logins_cannot_turn_off_row_level_security(DbLogin login)
    {
        await using var connection = await sql.OpenAsync(login);

        (await NumberOfAsync(connection, "ALTER SECURITY POLICY platform.TenantIsolation WITH (STATE = OFF)")).ShouldBe(PolicyChangeDenied);
        (await NumberOfAsync(connection, $"ALTER ROLE rls_cross_tenant ADD MEMBER [{SqlServerFixture.LoginName(login)}]")).ShouldBe(RoleChangeDenied);
        (await NumberOfAsync(connection, """
            ALTER FUNCTION platform.TenantAccessPredicate(@TenantId uniqueidentifier)
            RETURNS TABLE WITH SCHEMABINDING AS RETURN SELECT 1 AS [Allowed]
            """)).ShouldBe(MissingOrDenied);
    }

    [Fact]
    public async Task Provisioning_again_keeps_every_login_in_its_roles()
    {
        await sql.ProvisionAsync();

        foreach (var login in Enum.GetValues<DbLogin>())
        {
            await using var connection = await sql.OpenAsync(login);
            (await ScalarAsync(connection, "SELECT USER_NAME()")).ShouldBe(SqlServerFixture.LoginName(login));
        }

        await using var tenantApi = await sql.OpenAsync(DbLogin.TenantApi);
        (await ScalarAsync(tenantApi, "SELECT CAST(IS_MEMBER(N'app_tenant_api') AS nvarchar(1))")).ShouldBe("1");
    }

    [Theory]
    [InlineData("INSERT INTO app.Store (Id, TenantId, Slug, Name, TimeZone, TaxMarket, CloseoutHour, Status, CreatedAtUtc, UpdatedAtUtc) VALUES (NEWID(), NEWID(), 'p', 'p', 'UTC', 'US', 4, 'Active', SYSUTCDATETIME(), SYSUTCDATETIME())")]
    [InlineData("UPDATE app.Store SET Name = N'Changed'")]
    [InlineData("DELETE FROM app.Store")]
    public async Task The_platform_api_login_cannot_write_tenant_rows(string statement)
    {
        await using var connection = await sql.OpenAsync(DbLogin.PlatformApi);

        (await NumberOfAsync(connection, statement)).ShouldBe(PermissionDenied);
    }

    [Theory]
    [InlineData(DbLogin.TenantApi)]
    [InlineData(DbLogin.PlatformApi)]
    [InlineData(DbLogin.Jobs)]
    [InlineData(DbLogin.Migrator)]
    public async Task Provisioning_gives_each_login_english_messages_so_constraint_names_can_be_matched(DbLogin login)
    {
        var name = SqlServerFixture.LoginName(login);
        try
        {
            await using (var admin = await sql.OpenAsync())
            await using (var command = new SqlCommand($"ALTER LOGIN [{name}] WITH DEFAULT_LANGUAGE = [Deutsch]", admin))
            {
                await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
            }

            await sql.ProvisionAsync();

            // A new physical connection reads the login's default language; a pooled one keeps the language it opened with.
            await using var connection = new SqlConnection(new SqlConnectionStringBuilder(sql.ConnectionStringFor(login)) { Pooling = false }.ConnectionString);
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            (await ScalarAsync(connection, "SELECT @@LANGUAGE")).ShouldBe("us_english");
        }
        finally
        {
            await using var admin = await sql.OpenAsync();
            await using var restore = new SqlCommand($"ALTER LOGIN [{name}] WITH DEFAULT_LANGUAGE = [us_english]", admin);
            await restore.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }
    }

    [Theory]
    [InlineData("SELECT TOP (1) TextBody FROM ops.OutgoingEmail")]
    [InlineData("SELECT TOP (1) TokenHash FROM ops.PasswordReset")]
    [InlineData("DELETE FROM ops.OutgoingEmail")]
    public async Task The_platform_api_login_cannot_reach_queued_emails_or_reset_links(string statement)
    {
        await using var connection = await sql.OpenAsync(DbLogin.PlatformApi);

        (await NumberOfAsync(connection, statement)).ShouldBe(PermissionDenied);
    }

    private static async Task<string?> ScalarAsync(SqlConnection connection, string query)
    {
        await using var command = new SqlCommand(query, connection);
        return (string?)await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<int> NumberOfAsync(SqlConnection connection, string statement)
    {
        await using var command = new SqlCommand(statement, connection);
        return (await Should.ThrowAsync<SqlException>(() => command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken))).Number;
    }
}
