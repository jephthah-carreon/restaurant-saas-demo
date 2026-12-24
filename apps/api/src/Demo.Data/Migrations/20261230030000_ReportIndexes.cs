using Demo.Data.Migrating;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>Indexes that hold what the reports read of the orders (D12.1 (2)).</summary>
    public partial class ReportIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OrderLine_TenantId_OrderId_ParentLineId",
                schema: "app",
                table: "OrderLine");

            migrationBuilder.DropIndex(
                name: "IX_Order_TenantId_StoreId_BusinessDate_Number",
                schema: "app",
                table: "Order");

            migrationBuilder.CreateIndex(
                name: "IX_Refund_TenantId_BusinessDate",
                schema: "app",
                table: "Refund",
                columns: new[] { "TenantId", "BusinessDate" })
                .Annotation("SqlServer:Include", new[] { "OrderId", "LocalHour", "Status", "Reason", "TaxMinor", "TipMinor" })
                .Annotation("SqlServer:Online", true);

            migrationBuilder.CreateIndex(
                name: "IX_OrderLine_TenantId_OrderId_ParentLineId",
                schema: "app",
                table: "OrderLine",
                columns: new[] { "TenantId", "OrderId", "ParentLineId" })
                .Annotation("SqlServer:Include", new[] { "Kind", "MenuItemId", "Quantity", "TotalMinor", "DiscountMinor" })
                .Annotation("SqlServer:Online", true);

            migrationBuilder.CreateIndex(
                name: "IX_Order_TenantId_StoreId_BusinessDate_Number",
                schema: "app",
                table: "Order",
                columns: new[] { "TenantId", "StoreId", "BusinessDate", "Number" },
                unique: true)
                .Annotation("SqlServer:Include", new[] { "LocalHour", "Source", "Type", "Currency", "PricesIncludeTax", "Status", "PaymentStatus", "TaxMinor", "TipMinor" })
                .Annotation("SqlServer:Online", true);

            // For what runs over months or years of orders. The columns are those of the sales figures.
            migrationBuilder.CreateColumnstoreIndex(
                "NCCI_Order",
                "app",
                "Order",
                ["TenantId", "StoreId", "BusinessDate", "LocalHour", "Id", "Source", "Type", "Currency", "PricesIncludeTax", "Status", "PaymentStatus", "TaxMinor", "TipMinor"]);
            migrationBuilder.CreateColumnstoreIndex(
                "NCCI_OrderLine", "app", "OrderLine", ["TenantId", "OrderId", "Id", "Kind", "MenuItemId", "Quantity", "TotalMinor", "DiscountMinor"]);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "NCCI_OrderLine", schema: "app", table: "OrderLine");
            migrationBuilder.DropIndex(name: "NCCI_Order", schema: "app", table: "Order");

            migrationBuilder.DropIndex(
                name: "IX_Refund_TenantId_BusinessDate",
                schema: "app",
                table: "Refund");

            migrationBuilder.DropIndex(
                name: "IX_OrderLine_TenantId_OrderId_ParentLineId",
                schema: "app",
                table: "OrderLine");

            migrationBuilder.DropIndex(
                name: "IX_Order_TenantId_StoreId_BusinessDate_Number",
                schema: "app",
                table: "Order");

            migrationBuilder.CreateIndex(
                name: "IX_OrderLine_TenantId_OrderId_ParentLineId",
                schema: "app",
                table: "OrderLine",
                columns: new[] { "TenantId", "OrderId", "ParentLineId" });

            migrationBuilder.CreateIndex(
                name: "IX_Order_TenantId_StoreId_BusinessDate_Number",
                schema: "app",
                table: "Order",
                columns: new[] { "TenantId", "StoreId", "BusinessDate", "Number" },
                unique: true);
        }
    }
}
