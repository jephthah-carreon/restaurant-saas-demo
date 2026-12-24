using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>Clears a visitor's restaurant away once its day, or two unused hours, are over (D21.1 (4)).</summary>
    public partial class ClearVisitorRestaurants : Migration
    {
        private static readonly string[] _schemas = ["app", "audit", "identity", "ops", "platform"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "LastUsedAtUtc",
                schema: "platform",
                table: "DemoSlot",
                type: "datetime2",
                nullable: true);

            migrationBuilder.Sql("GRANT UPDATE ON [platform].[DemoSlot] ([LastUsedAtUtc]) TO [app_tenant_api];");

            // A visitor's restaurant goes with its audit entries, which no login may delete. The procedure runs as a user
            // nobody can sign in as, and that user's only way in is this procedure.
            migrationBuilder.Sql("""
                CREATE USER [visitor_cleanup] WITHOUT LOGIN;
                ALTER ROLE [rls_cross_tenant] ADD MEMBER [visitor_cleanup];
                -- So a table in a schema it can't delete from stops it, in place of being passed over.
                GRANT VIEW DEFINITION TO [visitor_cleanup];
                """);
            foreach (var schema in _schemas)
            {
                migrationBuilder.Sql($"GRANT SELECT, DELETE ON SCHEMA::[{schema}] TO [visitor_cleanup];");
            }

            migrationBuilder.Sql("GRANT UPDATE ON [platform].[DemoSlot] TO [visitor_cleanup];");
            migrationBuilder.Sql("""
                CREATE PROCEDURE ops.DeleteVisitorRestaurant @TenantId uniqueidentifier, @ReleasedAtUtc datetime2
                WITH EXECUTE AS 'visitor_cleanup'
                AS
                SET NOCOUNT, XACT_ABORT ON;
                IF NOT EXISTS (SELECT 1 FROM platform.Tenant WHERE Id = @TenantId AND VisitorId IS NOT NULL)
                    THROW 50001, 'This restaurant isn''t a visitor''s, so it can''t be cleared away.', 1;

                BEGIN TRANSACTION;

                -- Its own accounts, read before the memberships that tell them go.
                DECLARE @Accounts TABLE (Id uniqueidentifier PRIMARY KEY);
                INSERT INTO @Accounts (Id)
                SELECT account.Id
                FROM [identity].[User] AS account
                WHERE account.IsDemoPersona = 1
                    AND EXISTS (SELECT 1 FROM app.Membership AS mine WHERE mine.UserId = account.Id AND mine.TenantId = @TenantId)
                    AND NOT EXISTS (SELECT 1 FROM app.Membership AS other WHERE other.UserId = account.Id AND other.TenantId <> @TenantId);

                UPDATE platform.DemoSlot
                SET TenantId = NULL, ClaimedAtUtc = NULL, LastUsedAtUtc = NULL, ReleasedAtUtc = @ReleasedAtUtc
                WHERE TenantId = @TenantId;

                -- Every table that names a tenant, each after the tables that point to it.
                DECLARE @Left TABLE (Id int PRIMARY KEY);
                INSERT INTO @Left (Id)
                SELECT tables.object_id
                FROM sys.tables AS tables
                JOIN sys.columns AS columns ON columns.object_id = tables.object_id AND columns.name = N'TenantId';

                DECLARE @Table int, @Sql nvarchar(max);
                WHILE EXISTS (SELECT 1 FROM @Left)
                BEGIN
                    SET @Table = (
                        SELECT TOP (1) candidate.Id
                        FROM @Left AS candidate
                        WHERE NOT EXISTS (
                            SELECT 1
                            FROM sys.foreign_keys AS link
                            JOIN @Left AS child ON child.Id = link.parent_object_id
                            WHERE link.referenced_object_id = candidate.Id AND link.parent_object_id <> candidate.Id)
                        ORDER BY candidate.Id);
                    IF @Table IS NULL
                        THROW 50002, 'Tables that name a tenant point to each other in a circle, so none can go first.', 1;

                    SET @Sql = CONCAT(N'DELETE FROM ', QUOTENAME(OBJECT_SCHEMA_NAME(@Table)), N'.', QUOTENAME(OBJECT_NAME(@Table)), N' WHERE TenantId = @TenantId;');
                    EXEC sys.sp_executesql @Sql, N'@TenantId uniqueidentifier', @TenantId;
                    DELETE FROM @Left WHERE Id = @Table;
                END;

                DELETE FROM [identity].[User] WHERE Id IN (SELECT Id FROM @Accounts);
                -- The one count the caller gets.
                SET NOCOUNT OFF;
                DELETE FROM platform.Tenant WHERE Id = @TenantId;

                COMMIT TRANSACTION;
                """);
            migrationBuilder.Sql("GRANT EXECUTE ON OBJECT::ops.DeleteVisitorRestaurant TO [app_jobs];");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP PROCEDURE ops.DeleteVisitorRestaurant;");
            migrationBuilder.Sql("DROP USER [visitor_cleanup];");
            migrationBuilder.Sql("REVOKE UPDATE ON [platform].[DemoSlot] ([LastUsedAtUtc]) FROM [app_tenant_api];");

            migrationBuilder.DropColumn(
                name: "LastUsedAtUtc",
                schema: "platform",
                table: "DemoSlot");
        }
    }
}
