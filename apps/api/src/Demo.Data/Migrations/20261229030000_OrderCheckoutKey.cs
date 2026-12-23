using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>One checkout request can't leave two orders.</summary>
    public partial class OrderCheckoutKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CheckoutKey",
                schema: "app",
                table: "Order",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Order_TenantId_CheckoutKey",
                schema: "app",
                table: "Order",
                columns: new[] { "TenantId", "CheckoutKey" },
                unique: true,
                filter: "[CheckoutKey] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Order_TenantId_CheckoutKey",
                schema: "app",
                table: "Order");

            migrationBuilder.DropColumn(
                name: "CheckoutKey",
                schema: "app",
                table: "Order");
        }
    }
}
