using Demo.Data.Connections;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Demo.Data.Migrating;

/// <summary>
/// Row-level security for tenant-owned tables. Each table gets a filter predicate, which hides other tenants' rows from
/// SELECT, UPDATE and DELETE, and block predicates after INSERT and after UPDATE, which refuse a row for another tenant.
/// A migration that adds a tenant-owned table calls <see cref="AddTable"/>; one that drops the table or changes its
/// <c>TenantId</c> calls <see cref="RemoveTable"/> first, because the policy is schema-bound.
/// </summary>
internal static class TenantRls
{
    public const string Policy = "[platform].[TenantIsolation]";

    public const string PredicateFunction = "[platform].[TenantAccessPredicate]";

    /// <summary>
    /// The role whose members see every tenant's rows, so row-level security doesn't limit them; their grants decide what
    /// they may change.
    /// </summary>
    public const string CrossTenantRole = "rls_cross_tenant";

    public static void CreatePolicy(MigrationBuilder migrationBuilder, string schema, string table)
    {
        migrationBuilder.Sql($"""
            CREATE FUNCTION {PredicateFunction}(@TenantId uniqueidentifier)
            RETURNS TABLE
            WITH SCHEMABINDING
            AS
            RETURN SELECT 1 AS [Allowed]
            WHERE @TenantId = CAST(SESSION_CONTEXT(N'{TenantSessionInterceptor.Key}') AS uniqueidentifier)
                OR IS_MEMBER(N'{CrossTenantRole}') = 1;
            """);

        migrationBuilder.Sql($"""
            CREATE SECURITY POLICY {Policy}
            {Predicates(schema, table)}
            WITH (STATE = ON, SCHEMABINDING = ON);
            """);
    }

    public static void DropPolicy(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql($"DROP SECURITY POLICY {Policy};");
        migrationBuilder.Sql($"DROP FUNCTION {PredicateFunction};");
    }

    public static void AddTable(MigrationBuilder migrationBuilder, string schema, string table) =>
        migrationBuilder.Sql($"ALTER SECURITY POLICY {Policy}\n{Predicates(schema, table)};");

    public static void RemoveTable(MigrationBuilder migrationBuilder, string schema, string table) =>
        migrationBuilder.Sql($"ALTER SECURITY POLICY {Policy}\n{DropPredicates(schema, table)};");

    internal static string Predicates(string schema, string table)
    {
        var target = $"[{schema}].[{table}]";
        return $"""
                ADD FILTER PREDICATE {PredicateFunction}([TenantId]) ON {target},
                ADD BLOCK PREDICATE {PredicateFunction}([TenantId]) ON {target} AFTER INSERT,
                ADD BLOCK PREDICATE {PredicateFunction}([TenantId]) ON {target} AFTER UPDATE
            """;
    }

    internal static string DropPredicates(string schema, string table)
    {
        var target = $"[{schema}].[{table}]";
        return $"""
                DROP FILTER PREDICATE ON {target},
                DROP BLOCK PREDICATE ON {target} AFTER INSERT,
                DROP BLOCK PREDICATE ON {target} AFTER UPDATE
            """;
    }
}
