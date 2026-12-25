using System;
using Demo.Data.Migrating;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>Summaries of each store's trading days for the reports (D12.1 (3)), and how far they are.</summary>
    public partial class SalesSummaries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ProductDay",
                schema: "rpt",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    MenuItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Currency = table.Column<string>(type: "char(3)", unicode: false, fixedLength: true, maxLength: 3, nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    RefundedQuantity = table.Column<int>(type: "int", nullable: false),
                    GrossMinor = table.Column<long>(type: "bigint", nullable: false),
                    DiscountMinor = table.Column<long>(type: "bigint", nullable: false),
                    RefundMinor = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductDay", x => new { x.TenantId, x.StoreId, x.BusinessDate, x.MenuItemId, x.Currency });
                    table.ForeignKey(
                        name: "FK_ProductDay_Store_TenantId_StoreId",
                        columns: x => new { x.TenantId, x.StoreId },
                        principalSchema: "app",
                        principalTable: "Store",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_ProductDay_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "SalesDay",
                schema: "rpt",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Currency = table.Column<string>(type: "char(3)", unicode: false, fixedLength: true, maxLength: 3, nullable: false),
                    Source = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    Type = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    Orders = table.Column<int>(type: "int", nullable: false),
                    Refunds = table.Column<int>(type: "int", nullable: false),
                    GrossMinor = table.Column<long>(type: "bigint", nullable: false),
                    DiscountMinor = table.Column<long>(type: "bigint", nullable: false),
                    RefundMinor = table.Column<long>(type: "bigint", nullable: false),
                    TaxMinor = table.Column<long>(type: "bigint", nullable: false),
                    TaxRefundMinor = table.Column<long>(type: "bigint", nullable: false),
                    TipMinor = table.Column<long>(type: "bigint", nullable: false),
                    TipRefundMinor = table.Column<long>(type: "bigint", nullable: false),
                    FeeMinor = table.Column<long>(type: "bigint", nullable: false),
                    FeeRefundMinor = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SalesDay", x => new { x.TenantId, x.StoreId, x.BusinessDate, x.Source, x.Type, x.Currency });
                    table.ForeignKey(
                        name: "FK_SalesDay_Store_TenantId_StoreId",
                        columns: x => new { x.TenantId, x.StoreId },
                        principalSchema: "app",
                        principalTable: "Store",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_SalesDay_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "SalesHour",
                schema: "rpt",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Currency = table.Column<string>(type: "char(3)", unicode: false, fixedLength: true, maxLength: 3, nullable: false),
                    LocalHour = table.Column<int>(type: "int", nullable: false),
                    Orders = table.Column<int>(type: "int", nullable: false),
                    Refunds = table.Column<int>(type: "int", nullable: false),
                    GrossMinor = table.Column<long>(type: "bigint", nullable: false),
                    DiscountMinor = table.Column<long>(type: "bigint", nullable: false),
                    RefundMinor = table.Column<long>(type: "bigint", nullable: false),
                    TaxMinor = table.Column<long>(type: "bigint", nullable: false),
                    TaxRefundMinor = table.Column<long>(type: "bigint", nullable: false),
                    TipMinor = table.Column<long>(type: "bigint", nullable: false),
                    TipRefundMinor = table.Column<long>(type: "bigint", nullable: false),
                    FeeMinor = table.Column<long>(type: "bigint", nullable: false),
                    FeeRefundMinor = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SalesHour", x => new { x.TenantId, x.StoreId, x.BusinessDate, x.LocalHour, x.Currency });
                    table.ForeignKey(
                        name: "FK_SalesHour_Store_TenantId_StoreId",
                        columns: x => new { x.TenantId, x.StoreId },
                        principalSchema: "app",
                        principalTable: "Store",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_SalesHour_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "SummaryProgress",
                schema: "rpt",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false),
                    Watermark = table.Column<byte[]>(type: "binary(8)", fixedLength: true, maxLength: 8, nullable: false),
                    RefreshedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SummaryProgress", x => x.Id);
                    table.CheckConstraint("CK_SummaryProgress_One", "[Id] = 1");
                });

            migrationBuilder.CreateTable(
                name: "TaxDay",
                schema: "rpt",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Code = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    Rate = table.Column<decimal>(type: "decimal(7,6)", precision: 7, scale: 6, nullable: false),
                    Currency = table.Column<string>(type: "char(3)", unicode: false, fixedLength: true, maxLength: 3, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    TaxableMinor = table.Column<long>(type: "bigint", nullable: false),
                    TaxMinor = table.Column<long>(type: "bigint", nullable: false),
                    TaxableRefundMinor = table.Column<long>(type: "bigint", nullable: false),
                    TaxRefundMinor = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaxDay", x => new { x.TenantId, x.StoreId, x.BusinessDate, x.Code, x.Rate, x.Currency });
                    table.ForeignKey(
                        name: "FK_TaxDay_Store_TenantId_StoreId",
                        columns: x => new { x.TenantId, x.StoreId },
                        principalSchema: "app",
                        principalTable: "Store",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_TaxDay_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_Refund_RowVersion",
                schema: "app",
                table: "Refund",
                column: "RowVersion")
                .Annotation("SqlServer:Include", new[] { "TenantId", "OrderId", "BusinessDate" })
                .Annotation("SqlServer:Online", true);

            migrationBuilder.CreateIndex(
                name: "IX_Order_RowVersion",
                schema: "app",
                table: "Order",
                column: "RowVersion")
                .Annotation("SqlServer:Include", new[] { "TenantId", "StoreId", "BusinessDate" })
                .Annotation("SqlServer:Online", true);

            TenantRls.AddTable(migrationBuilder, Schemas.Reporting, "SalesDay");
            TenantRls.AddTable(migrationBuilder, Schemas.Reporting, "SalesHour");
            TenantRls.AddTable(migrationBuilder, Schemas.Reporting, "ProductDay");
            TenantRls.AddTable(migrationBuilder, Schemas.Reporting, "TaxDay");

            migrationBuilder.Sql("GRANT SELECT, DELETE ON SCHEMA::[rpt] TO [visitor_cleanup];");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("REVOKE SELECT, DELETE ON SCHEMA::[rpt] FROM [visitor_cleanup];");

            TenantRls.RemoveTable(migrationBuilder, Schemas.Reporting, "SalesDay");
            TenantRls.RemoveTable(migrationBuilder, Schemas.Reporting, "SalesHour");
            TenantRls.RemoveTable(migrationBuilder, Schemas.Reporting, "ProductDay");
            TenantRls.RemoveTable(migrationBuilder, Schemas.Reporting, "TaxDay");

            migrationBuilder.DropTable(
                name: "ProductDay",
                schema: "rpt");

            migrationBuilder.DropTable(
                name: "SalesDay",
                schema: "rpt");

            migrationBuilder.DropTable(
                name: "SalesHour",
                schema: "rpt");

            migrationBuilder.DropTable(
                name: "SummaryProgress",
                schema: "rpt");

            migrationBuilder.DropTable(
                name: "TaxDay",
                schema: "rpt");

            migrationBuilder.DropIndex(
                name: "IX_Refund_RowVersion",
                schema: "app",
                table: "Refund");

            migrationBuilder.DropIndex(
                name: "IX_Order_RowVersion",
                schema: "app",
                table: "Order");
        }
    }
}
