using Demo.Data.Migrating;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRowLevelSecurity : Migration
    {
        private static readonly string[] _roles = ["app_tenant_api", "app_platform_api", "app_jobs", TenantRls.CrossTenantRole];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var role in _roles)
            {
                migrationBuilder.Sql($"IF DATABASE_PRINCIPAL_ID(N'{role}') IS NULL CREATE ROLE [{role}];");
            }

            Grant(migrationBuilder, "app_tenant_api",
                (Schemas.App, "SELECT, INSERT, UPDATE, DELETE"),
                (Schemas.Platform, "SELECT"),
                (Schemas.Identity, "SELECT, INSERT, UPDATE, DELETE"),
                (Schemas.Audit, "SELECT, INSERT"),
                (Schemas.Operations, "SELECT, INSERT, UPDATE"),
                (Schemas.Reporting, "SELECT"));

            Grant(migrationBuilder, "app_platform_api",
                (Schemas.App, "SELECT"),
                (Schemas.Platform, "SELECT, INSERT, UPDATE, DELETE"),
                (Schemas.Identity, "SELECT"),
                (Schemas.Audit, "SELECT"),
                (Schemas.Operations, "SELECT"),
                (Schemas.Reporting, "SELECT"));

            Grant(migrationBuilder, "app_jobs",
                (Schemas.App, "SELECT, INSERT, UPDATE, DELETE"),
                (Schemas.Platform, "SELECT"),
                (Schemas.Identity, "SELECT"),
                (Schemas.Audit, "SELECT, INSERT"),
                (Schemas.Operations, "SELECT, INSERT, UPDATE, DELETE"),
                (Schemas.Reporting, "SELECT, INSERT, UPDATE, DELETE"));

            TenantRls.CreatePolicy(migrationBuilder, Schemas.App, "Store");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            TenantRls.DropPolicy(migrationBuilder);

            foreach (var role in _roles)
            {
                migrationBuilder.Sql($"""
                    IF DATABASE_PRINCIPAL_ID(N'{role}') IS NOT NULL
                    BEGIN
                        DECLARE @drop nvarchar(max) = N'';
                        SELECT @drop += N'ALTER ROLE [{role}] DROP MEMBER ' + QUOTENAME(member.name) + N';'
                        FROM sys.database_role_members AS link
                        JOIN sys.database_principals AS member ON member.principal_id = link.member_principal_id
                        WHERE link.role_principal_id = DATABASE_PRINCIPAL_ID(N'{role}');
                        EXEC sys.sp_executesql @drop;
                        DROP ROLE [{role}];
                    END
                    """);
            }
        }

        private static void Grant(MigrationBuilder migrationBuilder, string role, params (string Schema, string Permissions)[] grants)
        {
            foreach (var (schema, permissions) in grants)
            {
                migrationBuilder.Sql($"GRANT {permissions} ON SCHEMA::[{schema}] TO [{role}];");
            }
        }
    }
}
