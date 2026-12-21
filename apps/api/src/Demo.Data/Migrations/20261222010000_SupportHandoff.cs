using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>
    /// Support sessions on the tenant's host (M2-B2): the admin's name kept on the session, a one-time handoff code, and the
    /// tenant login's right to use the code and mark the session seen, and nothing else.
    /// </summary>
    public partial class SupportHandoff : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AdminName",
                schema: "platform",
                table: "SupportSession",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.Sql("""
                UPDATE session SET AdminName = staff.DisplayName
                FROM [platform].[SupportSession] AS session
                JOIN [platform].[PlatformUser] AS staff ON staff.Id = session.PlatformUserId;
                """);

            migrationBuilder.AddColumn<byte[]>(
                name: "HandoffCodeHash",
                schema: "platform",
                table: "SupportSession",
                type: "binary(32)",
                fixedLength: true,
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "HandoffExpiresAtUtc",
                schema: "platform",
                table: "SupportSession",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_SupportSession_HandoffCode",
                schema: "platform",
                table: "SupportSession",
                column: "HandoffCodeHash",
                unique: true,
                filter: "[HandoffCodeHash] IS NOT NULL");

            migrationBuilder.Sql(
                "GRANT UPDATE ON [platform].[SupportSession] ([HandoffCodeHash], [HandoffExpiresAtUtc], [LastSeenAtUtc]) TO [app_tenant_api];");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "REVOKE UPDATE ON [platform].[SupportSession] ([HandoffCodeHash], [HandoffExpiresAtUtc], [LastSeenAtUtc]) FROM [app_tenant_api];");

            migrationBuilder.DropIndex(
                name: "IX_SupportSession_HandoffCode",
                schema: "platform",
                table: "SupportSession");

            migrationBuilder.DropColumn(name: "HandoffExpiresAtUtc", schema: "platform", table: "SupportSession");
            migrationBuilder.DropColumn(name: "HandoffCodeHash", schema: "platform", table: "SupportSession");
            migrationBuilder.DropColumn(name: "AdminName", schema: "platform", table: "SupportSession");
        }
    }
}
