using System;
using Demo.Data.Migrating;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <inheritdoc />
    public partial class SupportSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SupportSession",
                schema: "platform",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlatformUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    StartedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastSeenAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EndedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    EndedBy = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: true),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupportSession", session => session.Id);
                    table.ForeignKey(
                        name: "FK_SupportSession_PlatformUser_PlatformUserId",
                        column: session => session.PlatformUserId,
                        principalSchema: "platform",
                        principalTable: "PlatformUser",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SupportSession_Tenant_TenantId",
                        column: session => session.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_SupportSession_OpenPerAdmin",
                schema: "platform",
                table: "SupportSession",
                column: "PlatformUserId",
                unique: true,
                filter: "[EndedAtUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_SupportSession_TenantId_StartedAtUtc",
                schema: "platform",
                table: "SupportSession",
                columns: new[] { "TenantId", "StartedAtUtc" });

            // The tenant login reads the platform schema; the policy leaves it only its own tenant's sessions.
            TenantRls.AddTable(migrationBuilder, Schemas.Platform, "SupportSession");

            // The worker closes sessions that reached a limit.
            migrationBuilder.Sql("GRANT UPDATE ON [platform].[SupportSession] TO [app_jobs];");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            TenantRls.RemoveTable(migrationBuilder, Schemas.Platform, "SupportSession");

            migrationBuilder.DropTable(
                name: "SupportSession",
                schema: "platform");
        }
    }
}
