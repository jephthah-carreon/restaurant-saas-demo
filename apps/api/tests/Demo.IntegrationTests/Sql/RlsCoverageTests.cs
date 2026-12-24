using Demo.Data.Migrating;
using Microsoft.Data.SqlClient;

namespace Demo.IntegrationTests.Sql;

/// <summary>Every table with a <c>TenantId</c> column is under the row-level security policy, unless it is a named catalog table.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class RlsCoverageTests(SqlServerFixture sql)
{
    /// <summary>
    /// Platform catalog tables, read before a tenant is known; the tenant they describe isn't their owner. And the outbox,
    /// which the dispatcher reads across tenants: its payloads are prompts with no personal data (D11.1 (4)).
    /// </summary>
    private static readonly string[] _outsideThePolicy =
        ["[ops].[OutboxMessage]", "[platform].[DemoSlot]", "[platform].[TenantHost]", "[platform].[TenantPlacement]"];

    private const string TablesOutsideThePolicy = """
        SELECT QUOTENAME(s.name) + N'.' + QUOTENAME(t.name)
        FROM sys.tables AS t
        JOIN sys.schemas AS s ON s.schema_id = t.schema_id
        WHERE t.is_ms_shipped = 0
            AND EXISTS (SELECT 1 FROM sys.columns AS c WHERE c.object_id = t.object_id AND c.name = N'TenantId')
            AND (SELECT COUNT(DISTINCT p.predicate_type_desc + ISNULL(p.operation_desc, N''))
                FROM sys.security_predicates AS p
                JOIN sys.security_policies AS policy ON policy.object_id = p.object_id AND policy.is_enabled = 1
                WHERE p.target_object_id = t.object_id
                    AND p.predicate_definition LIKE N'%[[]platform].[[]TenantAccessPredicate]([[]TenantId])%'
                    AND (p.predicate_type_desc = N'FILTER'
                        OR p.operation_desc IN (N'AFTER INSERT', N'AFTER UPDATE'))) < 3
        ORDER BY 1
        """;

    [Fact]
    public async Task Every_table_with_a_tenant_id_has_the_filter_and_both_block_predicates()
    {
        await using var connection = await sql.OpenAsync();

        (await TablesOutsideThePolicyAsync(connection, null)).ShouldBe(_outsideThePolicy);
    }

    [Fact]
    public async Task The_coverage_check_finds_a_new_tenant_table_until_it_joins_the_policy()
    {
        await using var connection = await sql.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await ExecuteAsync(connection, transaction,
            "CREATE TABLE app.CoverageProbe (Id uniqueidentifier NOT NULL PRIMARY KEY, TenantId uniqueidentifier NOT NULL)");

        var before = await TablesOutsideThePolicyAsync(connection, transaction);
        await ExecuteAsync(connection, transaction,
            $"ALTER SECURITY POLICY {TenantRls.Policy}\n{TenantRls.Predicates("app", "CoverageProbe")}");
        var after = await TablesOutsideThePolicyAsync(connection, transaction);
        await transaction.RollbackAsync(TestContext.Current.CancellationToken);

        before.ShouldContain("[app].[CoverageProbe]");
        after.ShouldBe(_outsideThePolicy);
    }

    [Fact]
    public async Task Only_the_platform_api_jobs_migrator_and_visitor_cleanup_are_in_the_cross_tenant_role()
    {
        await using var connection = await sql.OpenAsync();

        var members = await ColumnAsync(connection, null, $"""
            SELECT CONCAT(member.name, IIF(member.authentication_type_desc = 'NONE', ' (no login)', ''))
            FROM sys.database_role_members AS link
            JOIN sys.database_principals AS member ON member.principal_id = link.member_principal_id
            WHERE link.role_principal_id = DATABASE_PRINCIPAL_ID(N'{TenantRls.CrossTenantRole}')
            ORDER BY member.name
            """);

        members.ShouldBe([
            SqlServerFixture.LoginName(DbLogin.Jobs),
            SqlServerFixture.LoginName(DbLogin.Migrator),
            SqlServerFixture.LoginName(DbLogin.PlatformApi),
            "visitor_cleanup (no login)",
        ]);
    }

    private static Task<List<string>> TablesOutsideThePolicyAsync(SqlConnection connection, SqlTransaction? transaction) =>
        ColumnAsync(connection, transaction, TablesOutsideThePolicy);

    private static async Task<List<string>> ColumnAsync(SqlConnection connection, SqlTransaction? transaction, string query)
    {
        await using var command = new SqlCommand(query, connection, transaction);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var values = new List<string>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }

    private static async Task ExecuteAsync(SqlConnection connection, SqlTransaction transaction, string statement)
    {
        await using var command = new SqlCommand(statement, connection, transaction);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }
}
