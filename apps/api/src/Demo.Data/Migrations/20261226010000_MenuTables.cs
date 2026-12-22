using System;
using Demo.Data.Migrating;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>The menu, its items and modifiers, and tax categories (M3-B2), under the tenant row-level security policy, with the starting rows for the tenants that exist.</summary>
    public partial class MenuTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Menu",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Menu", x => x.Id);
                    table.UniqueConstraint("AK_Menu_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_Menu_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ModifierGroup",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    KitchenName = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    MinSelections = table.Column<int>(type: "int", nullable: false),
                    MaxSelections = table.Column<int>(type: "int", nullable: true),
                    FreeSelections = table.Column<int>(type: "int", nullable: false),
                    ArchivedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ModifierGroup", x => x.Id);
                    table.UniqueConstraint("AK_ModifierGroup_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_ModifierGroup_FreeSelections", "[FreeSelections] >= 0");
                    table.CheckConstraint("CK_ModifierGroup_MaxSelections", "[MaxSelections] >= 1 AND [MaxSelections] >= [MinSelections]");
                    table.CheckConstraint("CK_ModifierGroup_MinSelections", "[MinSelections] >= 0");
                    table.ForeignKey(
                        name: "FK_ModifierGroup_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "TaxCategory",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaxCategory", x => x.Id);
                    table.UniqueConstraint("AK_TaxCategory_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_TaxCategory_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Category",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MenuId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    ArchivedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Category", x => x.Id);
                    table.UniqueConstraint("AK_Category_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_Category_Menu_TenantId_MenuId",
                        columns: x => new { x.TenantId, x.MenuId },
                        principalSchema: "app",
                        principalTable: "Menu",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_Category_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "MenuItem",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    BasePrice = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: false),
                    TaxCategoryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DietaryTags = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ArchivedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MenuItem", x => x.Id);
                    table.UniqueConstraint("AK_MenuItem_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_MenuItem_BasePrice", "[BasePrice] >= 0");
                    table.ForeignKey(
                        name: "FK_MenuItem_TaxCategory_TenantId_TaxCategoryId",
                        columns: x => new { x.TenantId, x.TaxCategoryId },
                        principalSchema: "app",
                        principalTable: "TaxCategory",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_MenuItem_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ModifierOption",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ModifierGroupId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    PriceDelta = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: false),
                    TaxCategoryId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IsDefault = table.Column<bool>(type: "bit", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    ArchivedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ModifierOption", x => x.Id);
                    table.UniqueConstraint("AK_ModifierOption_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_ModifierOption_PriceDelta", "[PriceDelta] >= 0");
                    table.ForeignKey(
                        name: "FK_ModifierOption_ModifierGroup_TenantId_ModifierGroupId",
                        columns: x => new { x.TenantId, x.ModifierGroupId },
                        principalSchema: "app",
                        principalTable: "ModifierGroup",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_ModifierOption_TaxCategory_TenantId_TaxCategoryId",
                        columns: x => new { x.TenantId, x.TaxCategoryId },
                        principalSchema: "app",
                        principalTable: "TaxCategory",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_ModifierOption_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "CategoryItem",
                schema: "app",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CategoryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MenuItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CategoryItem", x => new { x.TenantId, x.CategoryId, x.MenuItemId });
                    table.ForeignKey(
                        name: "FK_CategoryItem_Category_TenantId_CategoryId",
                        columns: x => new { x.TenantId, x.CategoryId },
                        principalSchema: "app",
                        principalTable: "Category",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_CategoryItem_MenuItem_TenantId_MenuItemId",
                        columns: x => new { x.TenantId, x.MenuItemId },
                        principalSchema: "app",
                        principalTable: "MenuItem",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_CategoryItem_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "MenuItemModifierGroup",
                schema: "app",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MenuItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ModifierGroupId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    MinSelections = table.Column<int>(type: "int", nullable: true),
                    MaxSelections = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MenuItemModifierGroup", x => new { x.TenantId, x.MenuItemId, x.ModifierGroupId });
                    table.CheckConstraint("CK_MenuItemModifierGroup_MaxSelections", "[MaxSelections] >= 1 AND [MaxSelections] >= [MinSelections]");
                    table.CheckConstraint("CK_MenuItemModifierGroup_MinSelections", "[MinSelections] >= 0");
                    table.ForeignKey(
                        name: "FK_MenuItemModifierGroup_MenuItem_TenantId_MenuItemId",
                        columns: x => new { x.TenantId, x.MenuItemId },
                        principalSchema: "app",
                        principalTable: "MenuItem",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_MenuItemModifierGroup_ModifierGroup_TenantId_ModifierGroupId",
                        columns: x => new { x.TenantId, x.ModifierGroupId },
                        principalSchema: "app",
                        principalTable: "ModifierGroup",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_MenuItemModifierGroup_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_Category_TenantId_MenuId",
                schema: "app",
                table: "Category",
                columns: new[] { "TenantId", "MenuId" });

            migrationBuilder.CreateIndex(
                name: "IX_CategoryItem_TenantId_MenuItemId",
                schema: "app",
                table: "CategoryItem",
                columns: new[] { "TenantId", "MenuItemId" });

            migrationBuilder.CreateIndex(
                name: "IX_Menu_TenantId_Name",
                schema: "app",
                table: "Menu",
                columns: new[] { "TenantId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MenuItem_TenantId_TaxCategoryId",
                schema: "app",
                table: "MenuItem",
                columns: new[] { "TenantId", "TaxCategoryId" });

            migrationBuilder.CreateIndex(
                name: "IX_MenuItemModifierGroup_TenantId_ModifierGroupId",
                schema: "app",
                table: "MenuItemModifierGroup",
                columns: new[] { "TenantId", "ModifierGroupId" });

            migrationBuilder.CreateIndex(
                name: "IX_ModifierOption_TenantId_ModifierGroupId",
                schema: "app",
                table: "ModifierOption",
                columns: new[] { "TenantId", "ModifierGroupId" });

            migrationBuilder.CreateIndex(
                name: "IX_ModifierOption_TenantId_TaxCategoryId",
                schema: "app",
                table: "ModifierOption",
                columns: new[] { "TenantId", "TaxCategoryId" });

            migrationBuilder.CreateIndex(
                name: "IX_TaxCategory_TenantId_Kind",
                schema: "app",
                table: "TaxCategory",
                columns: new[] { "TenantId", "Kind" },
                unique: true);

            migrationBuilder.Sql("""
                INSERT INTO app.Menu (Id, TenantId, Name, CreatedAtUtc, UpdatedAtUtc)
                SELECT NEWID(), Id, N'Main', SYSUTCDATETIME(), SYSUTCDATETIME() FROM platform.Tenant;

                INSERT INTO app.TaxCategory (Id, TenantId, Kind, Name, CreatedAtUtc, UpdatedAtUtc)
                SELECT NEWID(), tenant.Id, category.Kind, category.Name, SYSUTCDATETIME(), SYSUTCDATETIME()
                FROM platform.Tenant AS tenant
                CROSS JOIN (VALUES ('PreparedFood', N'Prepared food'), ('SoftDrink', N'Canned and bottled soft drinks'),
                                   ('NonTaxable', N'Not taxed')) AS category (Kind, Name);
                """);

            TenantRls.AddTable(migrationBuilder, Schemas.App, "Menu");
            TenantRls.AddTable(migrationBuilder, Schemas.App, "TaxCategory");
            TenantRls.AddTable(migrationBuilder, Schemas.App, "Category");
            TenantRls.AddTable(migrationBuilder, Schemas.App, "MenuItem");
            TenantRls.AddTable(migrationBuilder, Schemas.App, "ModifierGroup");
            TenantRls.AddTable(migrationBuilder, Schemas.App, "ModifierOption");
            TenantRls.AddTable(migrationBuilder, Schemas.App, "CategoryItem");
            TenantRls.AddTable(migrationBuilder, Schemas.App, "MenuItemModifierGroup");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            TenantRls.RemoveTable(migrationBuilder, Schemas.App, "Menu");
            TenantRls.RemoveTable(migrationBuilder, Schemas.App, "TaxCategory");
            TenantRls.RemoveTable(migrationBuilder, Schemas.App, "Category");
            TenantRls.RemoveTable(migrationBuilder, Schemas.App, "MenuItem");
            TenantRls.RemoveTable(migrationBuilder, Schemas.App, "ModifierGroup");
            TenantRls.RemoveTable(migrationBuilder, Schemas.App, "ModifierOption");
            TenantRls.RemoveTable(migrationBuilder, Schemas.App, "CategoryItem");
            TenantRls.RemoveTable(migrationBuilder, Schemas.App, "MenuItemModifierGroup");

            migrationBuilder.DropTable(
                name: "CategoryItem",
                schema: "app");

            migrationBuilder.DropTable(
                name: "MenuItemModifierGroup",
                schema: "app");

            migrationBuilder.DropTable(
                name: "ModifierOption",
                schema: "app");

            migrationBuilder.DropTable(
                name: "Category",
                schema: "app");

            migrationBuilder.DropTable(
                name: "MenuItem",
                schema: "app");

            migrationBuilder.DropTable(
                name: "ModifierGroup",
                schema: "app");

            migrationBuilder.DropTable(
                name: "Menu",
                schema: "app");

            migrationBuilder.DropTable(
                name: "TaxCategory",
                schema: "app");
        }
    }
}
