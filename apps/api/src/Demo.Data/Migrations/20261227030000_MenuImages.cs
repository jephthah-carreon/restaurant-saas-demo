using System;
using Demo.Data.Migrating;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>Photos for the menu's items, as WebP files in the blob store (D19.3).</summary>
    public partial class MenuImages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ImageId",
                schema: "app",
                table: "MenuItem",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MenuImage",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SmallWidth = table.Column<int>(type: "int", nullable: false),
                    SmallHeight = table.Column<int>(type: "int", nullable: false),
                    LargeWidth = table.Column<int>(type: "int", nullable: false),
                    LargeHeight = table.Column<int>(type: "int", nullable: false),
                    UnusedSinceUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MenuImage", x => x.Id);
                    table.UniqueConstraint("AK_MenuImage_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_MenuImage_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_MenuItem_TenantId_ImageId",
                schema: "app",
                table: "MenuItem",
                columns: new[] { "TenantId", "ImageId" });

            migrationBuilder.CreateIndex(
                name: "IX_MenuImage_TenantId_UnusedSinceUtc",
                schema: "app",
                table: "MenuImage",
                columns: new[] { "TenantId", "UnusedSinceUtc" },
                filter: "[UnusedSinceUtc] IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_MenuItem_MenuImage_TenantId_ImageId",
                schema: "app",
                table: "MenuItem",
                columns: new[] { "TenantId", "ImageId" },
                principalSchema: "app",
                principalTable: "MenuImage",
                principalColumns: new[] { "TenantId", "Id" });

            TenantRls.AddTable(migrationBuilder, Schemas.App, "MenuImage");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            TenantRls.RemoveTable(migrationBuilder, Schemas.App, "MenuImage");

            migrationBuilder.DropForeignKey(
                name: "FK_MenuItem_MenuImage_TenantId_ImageId",
                schema: "app",
                table: "MenuItem");

            migrationBuilder.DropTable(
                name: "MenuImage",
                schema: "app");

            migrationBuilder.DropIndex(
                name: "IX_MenuItem_TenantId_ImageId",
                schema: "app",
                table: "MenuItem");

            migrationBuilder.DropColumn(
                name: "ImageId",
                schema: "app",
                table: "MenuItem");
        }
    }
}
