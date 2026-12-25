using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>The combo offered to who buys an item alone (D14.2).</summary>
    public partial class MealUpgrades : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "MealUpgradeComboId",
                schema: "app",
                table: "MenuItem",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_MenuItem_TenantId_MealUpgradeComboId",
                schema: "app",
                table: "MenuItem",
                columns: new[] { "TenantId", "MealUpgradeComboId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_MenuItem_MealUpgradeComboId",
                schema: "app",
                table: "MenuItem",
                sql: "[MealUpgradeComboId] IS NULL OR [Kind] = 'Standard'");

            migrationBuilder.AddForeignKey(
                name: "FK_MenuItem_MenuItem_TenantId_MealUpgradeComboId",
                schema: "app",
                table: "MenuItem",
                columns: new[] { "TenantId", "MealUpgradeComboId" },
                principalSchema: "app",
                principalTable: "MenuItem",
                principalColumns: new[] { "TenantId", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_MenuItem_MenuItem_TenantId_MealUpgradeComboId",
                schema: "app",
                table: "MenuItem");

            migrationBuilder.DropIndex(
                name: "IX_MenuItem_TenantId_MealUpgradeComboId",
                schema: "app",
                table: "MenuItem");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MenuItem_MealUpgradeComboId",
                schema: "app",
                table: "MenuItem");

            migrationBuilder.DropColumn(
                name: "MealUpgradeComboId",
                schema: "app",
                table: "MenuItem");
        }
    }
}
