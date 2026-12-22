using System;
using Demo.Data.Migrating;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>The store menu tables: a store's own prices and hiding, and what is sold out.</summary>
    public partial class StoreMenuTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "StoreMenuItem",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MenuItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Price = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: true),
                    IsHidden = table.Column<bool>(type: "bit", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoreMenuItem", x => x.Id);
                    table.UniqueConstraint("AK_StoreMenuItem_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_StoreMenuItem_Price", "[Price] >= 0");
                    table.ForeignKey(
                        name: "FK_StoreMenuItem_MenuItem_TenantId_MenuItemId",
                        columns: x => new { x.TenantId, x.MenuItemId },
                        principalSchema: "app",
                        principalTable: "MenuItem",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_StoreMenuItem_Store_TenantId_StoreId",
                        columns: x => new { x.TenantId, x.StoreId },
                        principalSchema: "app",
                        principalTable: "Store",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_StoreMenuItem_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "StoreModifierOption",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ModifierOptionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PriceDelta = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: true),
                    IsHidden = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoreModifierOption", x => x.Id);
                    table.UniqueConstraint("AK_StoreModifierOption_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_StoreModifierOption_PriceDelta", "[PriceDelta] >= 0");
                    table.ForeignKey(
                        name: "FK_StoreModifierOption_ModifierOption_TenantId_ModifierOptionId",
                        columns: x => new { x.TenantId, x.ModifierOptionId },
                        principalSchema: "app",
                        principalTable: "ModifierOption",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_StoreModifierOption_Store_TenantId_StoreId",
                        columns: x => new { x.TenantId, x.StoreId },
                        principalSchema: "app",
                        principalTable: "Store",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_StoreModifierOption_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "StoreSoldOut",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MenuItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ModifierOptionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UntilUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    SetByMembershipId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoreSoldOut", x => x.Id);
                    table.UniqueConstraint("AK_StoreSoldOut_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_StoreSoldOut_ItemOrOption", "([MenuItemId] IS NULL AND [ModifierOptionId] IS NOT NULL) OR ([MenuItemId] IS NOT NULL AND [ModifierOptionId] IS NULL)");
                    table.ForeignKey(
                        name: "FK_StoreSoldOut_Membership_TenantId_SetByMembershipId",
                        columns: x => new { x.TenantId, x.SetByMembershipId },
                        principalSchema: "app",
                        principalTable: "Membership",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_StoreSoldOut_MenuItem_TenantId_MenuItemId",
                        columns: x => new { x.TenantId, x.MenuItemId },
                        principalSchema: "app",
                        principalTable: "MenuItem",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_StoreSoldOut_ModifierOption_TenantId_ModifierOptionId",
                        columns: x => new { x.TenantId, x.ModifierOptionId },
                        principalSchema: "app",
                        principalTable: "ModifierOption",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_StoreSoldOut_Store_TenantId_StoreId",
                        columns: x => new { x.TenantId, x.StoreId },
                        principalSchema: "app",
                        principalTable: "Store",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_StoreSoldOut_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_StoreMenuItem_TenantId_MenuItemId",
                schema: "app",
                table: "StoreMenuItem",
                columns: new[] { "TenantId", "MenuItemId" });

            migrationBuilder.CreateIndex(
                name: "IX_StoreMenuItem_TenantId_StoreId_MenuItemId",
                schema: "app",
                table: "StoreMenuItem",
                columns: new[] { "TenantId", "StoreId", "MenuItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StoreModifierOption_TenantId_ModifierOptionId",
                schema: "app",
                table: "StoreModifierOption",
                columns: new[] { "TenantId", "ModifierOptionId" });

            migrationBuilder.CreateIndex(
                name: "IX_StoreModifierOption_TenantId_StoreId_ModifierOptionId",
                schema: "app",
                table: "StoreModifierOption",
                columns: new[] { "TenantId", "StoreId", "ModifierOptionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StoreSoldOut_TenantId_MenuItemId",
                schema: "app",
                table: "StoreSoldOut",
                columns: new[] { "TenantId", "MenuItemId" });

            migrationBuilder.CreateIndex(
                name: "IX_StoreSoldOut_TenantId_ModifierOptionId",
                schema: "app",
                table: "StoreSoldOut",
                columns: new[] { "TenantId", "ModifierOptionId" });

            migrationBuilder.CreateIndex(
                name: "IX_StoreSoldOut_TenantId_SetByMembershipId",
                schema: "app",
                table: "StoreSoldOut",
                columns: new[] { "TenantId", "SetByMembershipId" });

            migrationBuilder.CreateIndex(
                name: "IX_StoreSoldOut_TenantId_StoreId_MenuItemId",
                schema: "app",
                table: "StoreSoldOut",
                columns: new[] { "TenantId", "StoreId", "MenuItemId" },
                unique: true,
                filter: "[MenuItemId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_StoreSoldOut_TenantId_StoreId_ModifierOptionId",
                schema: "app",
                table: "StoreSoldOut",
                columns: new[] { "TenantId", "StoreId", "ModifierOptionId" },
                unique: true,
                filter: "[ModifierOptionId] IS NOT NULL");

            TenantRls.AddTable(migrationBuilder, Schemas.App, "StoreMenuItem");
            TenantRls.AddTable(migrationBuilder, Schemas.App, "StoreModifierOption");
            TenantRls.AddTable(migrationBuilder, Schemas.App, "StoreSoldOut");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            TenantRls.RemoveTable(migrationBuilder, Schemas.App, "StoreMenuItem");
            TenantRls.RemoveTable(migrationBuilder, Schemas.App, "StoreModifierOption");
            TenantRls.RemoveTable(migrationBuilder, Schemas.App, "StoreSoldOut");

            migrationBuilder.DropTable(
                name: "StoreMenuItem",
                schema: "app");

            migrationBuilder.DropTable(
                name: "StoreModifierOption",
                schema: "app");

            migrationBuilder.DropTable(
                name: "StoreSoldOut",
                schema: "app");
        }
    }
}
