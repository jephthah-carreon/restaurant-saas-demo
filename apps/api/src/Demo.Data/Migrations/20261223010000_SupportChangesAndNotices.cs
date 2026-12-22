using System;
using Demo.Data.Migrating;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>
    /// "Allow changes" on a support session and the restaurant's notices (M2-B3). Platform staff and the worker write a
    /// notice as a session ends; the tenant login reads its own tenant's notices and may change only when one was read.
    /// </summary>
    public partial class SupportChangesAndNotices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ChangesAllowedAtUtc",
                schema: "platform",
                table: "SupportSession",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "TenantNotice",
                schema: "platform",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    SupportSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AdminName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    StartedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EndedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EndedBy = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    ChangesAllowed = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ReadAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantNotice", notice => notice.Id);
                    table.ForeignKey(
                        name: "FK_TenantNotice_Tenant_TenantId",
                        column: notice => notice.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_TenantNotice_TenantId_CreatedAtUtc",
                schema: "platform",
                table: "TenantNotice",
                columns: new[] { "TenantId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_AuditLog_SupportSession",
                schema: "audit",
                table: "AuditLog",
                columns: new[] { "TenantId", "SupportSessionId", "Seq" },
                filter: "[SupportSessionId] IS NOT NULL");

            TenantRls.AddTable(migrationBuilder, Schemas.Platform, "TenantNotice");

            // The worker ends sessions that reached a limit, and leaves their notices.
            migrationBuilder.Sql("GRANT INSERT ON [platform].[TenantNotice] TO [app_jobs];");
            migrationBuilder.Sql("GRANT UPDATE ON [platform].[TenantNotice] ([ReadAtUtc]) TO [app_tenant_api];");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("REVOKE UPDATE ON [platform].[TenantNotice] ([ReadAtUtc]) TO [app_tenant_api];");
            migrationBuilder.Sql("REVOKE INSERT ON [platform].[TenantNotice] TO [app_jobs];");
            TenantRls.RemoveTable(migrationBuilder, Schemas.Platform, "TenantNotice");

            migrationBuilder.DropIndex(
                name: "IX_AuditLog_SupportSession",
                schema: "audit",
                table: "AuditLog");

            migrationBuilder.DropTable(
                name: "TenantNotice",
                schema: "platform");

            migrationBuilder.DropColumn(
                name: "ChangesAllowedAtUtc",
                schema: "platform",
                table: "SupportSession");
        }
    }
}
