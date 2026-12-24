using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>The demo's twenty places for a visitor's own restaurant (D10.2), and whose restaurant a tenant is (D1.2m).</summary>
    public partial class DemoSlots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "VisitorId",
                schema: "platform",
                table: "Tenant",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DemoSlot",
                schema: "platform",
                columns: table => new
                {
                    Slug = table.Column<string>(type: "varchar(63)", unicode: false, maxLength: 63, nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ClaimedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReleasedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DemoSlot", x => x.Slug);
                    table.ForeignKey(
                        name: "FK_DemoSlot_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_Tenant_VisitorId",
                schema: "platform",
                table: "Tenant",
                column: "VisitorId",
                unique: true,
                filter: "[VisitorId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DemoSlot_TenantId",
                schema: "platform",
                table: "DemoSlot",
                column: "TenantId",
                unique: true,
                filter: "[TenantId] IS NOT NULL");

            migrationBuilder.Sql("""
                INSERT INTO platform.DemoSlot (Slug)
                SELECT CONCAT('demo-', RIGHT(CONCAT('0', value), 2)) FROM GENERATE_SERIES(1, 20);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DemoSlot",
                schema: "platform");

            migrationBuilder.DropIndex(
                name: "IX_Tenant_VisitorId",
                schema: "platform",
                table: "Tenant");

            migrationBuilder.DropColumn(
                name: "VisitorId",
                schema: "platform",
                table: "Tenant");
        }
    }
}
