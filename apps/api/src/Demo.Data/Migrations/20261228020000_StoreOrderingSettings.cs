using System;
using Demo.Data.Migrating;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>Which orders each store takes, and its preparation time and pickup slots.</summary>
    public partial class StoreOrderingSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "StoreOrderingSettings",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WebPickup = table.Column<bool>(type: "bit", nullable: false),
                    WebScheduledPickup = table.Column<bool>(type: "bit", nullable: false),
                    WebDelivery = table.Column<bool>(type: "bit", nullable: false),
                    WebTable = table.Column<bool>(type: "bit", nullable: false),
                    PosDineIn = table.Column<bool>(type: "bit", nullable: false),
                    PosPickup = table.Column<bool>(type: "bit", nullable: false),
                    KioskDineIn = table.Column<bool>(type: "bit", nullable: false),
                    KioskPickup = table.Column<bool>(type: "bit", nullable: false),
                    PrepMinutes = table.Column<int>(type: "int", nullable: false),
                    SlotMinutes = table.Column<int>(type: "int", nullable: false),
                    OrdersPerSlot = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoreOrderingSettings", x => x.Id);
                    table.UniqueConstraint("AK_StoreOrderingSettings_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_StoreOrderingSettings_OrdersPerSlot", "[OrdersPerSlot] BETWEEN 1 AND 100");
                    table.CheckConstraint("CK_StoreOrderingSettings_PrepMinutes", "[PrepMinutes] BETWEEN 5 AND 120");
                    table.CheckConstraint("CK_StoreOrderingSettings_SlotMinutes", "[SlotMinutes] IN (10, 15, 20, 30, 60)");
                    table.CheckConstraint("CK_StoreOrderingSettings_WebScheduledPickup", "[WebScheduledPickup] = 0 OR [WebPickup] = 1");
                    table.ForeignKey(
                        name: "FK_StoreOrderingSettings_Store_TenantId_StoreId",
                        columns: x => new { x.TenantId, x.StoreId },
                        principalSchema: "app",
                        principalTable: "Store",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_StoreOrderingSettings_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_StoreOrderingSettings_TenantId_StoreId",
                schema: "app",
                table: "StoreOrderingSettings",
                columns: new[] { "TenantId", "StoreId" },
                unique: true);

            TenantRls.AddTable(migrationBuilder, Schemas.App, "StoreOrderingSettings");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            TenantRls.RemoveTable(migrationBuilder, Schemas.App, "StoreOrderingSettings");

            migrationBuilder.DropTable(
                name: "StoreOrderingSettings",
                schema: "app");
        }
    }
}
