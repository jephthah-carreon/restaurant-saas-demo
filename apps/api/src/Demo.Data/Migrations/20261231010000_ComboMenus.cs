using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>Combos: what a menu item is, and the item an option of a combo stands for (D9.3).</summary>
    public partial class ComboMenus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "LinkedMenuItemId",
                schema: "app",
                table: "ModifierOption",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Kind",
                schema: "app",
                table: "MenuItem",
                type: "varchar(32)",
                unicode: false,
                maxLength: 32,
                nullable: false,
                defaultValue: "Standard");

            migrationBuilder.CreateIndex(
                name: "IX_ModifierOption_TenantId_LinkedMenuItemId",
                schema: "app",
                table: "ModifierOption",
                columns: new[] { "TenantId", "LinkedMenuItemId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_ModifierOption_OneTaxCategory",
                schema: "app",
                table: "ModifierOption",
                sql: "[LinkedMenuItemId] IS NULL OR [TaxCategoryId] IS NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_ModifierOption_MenuItem_TenantId_LinkedMenuItemId",
                schema: "app",
                table: "ModifierOption",
                columns: new[] { "TenantId", "LinkedMenuItemId" },
                principalSchema: "app",
                principalTable: "MenuItem",
                principalColumns: new[] { "TenantId", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ModifierOption_MenuItem_TenantId_LinkedMenuItemId",
                schema: "app",
                table: "ModifierOption");

            migrationBuilder.DropIndex(
                name: "IX_ModifierOption_TenantId_LinkedMenuItemId",
                schema: "app",
                table: "ModifierOption");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ModifierOption_OneTaxCategory",
                schema: "app",
                table: "ModifierOption");

            migrationBuilder.DropColumn(
                name: "LinkedMenuItemId",
                schema: "app",
                table: "ModifierOption");

            migrationBuilder.DropColumn(
                name: "Kind",
                schema: "app",
                table: "MenuItem");
        }
    }
}
