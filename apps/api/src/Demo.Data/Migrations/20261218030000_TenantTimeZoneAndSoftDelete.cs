using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <inheritdoc />
    public partial class TenantTimeZoneAndSoftDelete : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "DeletedAtUtc",
                schema: "platform",
                table: "Tenant",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TimeZone",
                schema: "platform",
                table: "Tenant",
                type: "varchar(64)",
                unicode: false,
                maxLength: 64,
                nullable: false,
                defaultValue: "UTC");

            // Existing tenants take their first store's time zone (by name); one without stores starts at UTC (D1.2g).
            migrationBuilder.Sql("""
                UPDATE tenant SET TimeZone = store.TimeZone
                FROM platform.Tenant AS tenant
                CROSS APPLY (SELECT TOP (1) TimeZone FROM app.Store WHERE TenantId = tenant.Id ORDER BY Name, Id) AS store;
                """);

            // The column needs no default once filled: the app always sets it.
            migrationBuilder.AlterColumn<string>(
                name: "TimeZone",
                schema: "platform",
                table: "Tenant",
                type: "varchar(64)",
                unicode: false,
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "varchar(64)",
                oldUnicode: false,
                oldMaxLength: 64,
                oldDefaultValue: "UTC");

            // The platform login writes tenant tables only through named procedures (D6.5 (3)). Suspending or deleting a
            // tenant ends its open sessions here, under row-level security as the caller.
            migrationBuilder.Sql("""
                CREATE PROCEDURE ops.EndTenantSessions @TenantId uniqueidentifier, @EndedAtUtc datetime2
                AS
                SET NOCOUNT OFF;
                UPDATE ops.UserSession
                SET RevokedAtUtc = @EndedAtUtc
                WHERE TenantId = @TenantId AND RevokedAtUtc IS NULL AND ExpiresAtUtc > @EndedAtUtc;
                """);
            migrationBuilder.Sql("GRANT EXECUTE ON OBJECT::ops.EndTenantSessions TO [app_platform_api];");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP PROCEDURE ops.EndTenantSessions;");

            migrationBuilder.DropColumn(
                name: "DeletedAtUtc",
                schema: "platform",
                table: "Tenant");

            migrationBuilder.DropColumn(
                name: "TimeZone",
                schema: "platform",
                table: "Tenant");
        }
    }
}
