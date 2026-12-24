using System;
using Demo.Data.Migrating;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>Each refund keeps its part of every tax and when it was sent, and a line can have a share of an amount.</summary>
    public partial class RefundTaxShares : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_RefundLine_Quantity",
                schema: "app",
                table: "RefundLine");

            migrationBuilder.AddColumn<DateTime>(
                name: "SentAtUtc",
                schema: "app",
                table: "Refund",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RefundLineTax",
                schema: "app",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RefundId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderLineId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderTaxId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TaxMinor = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RefundLineTax", x => new { x.TenantId, x.RefundId, x.OrderLineId, x.OrderTaxId });
                    table.CheckConstraint("CK_RefundLineTax_TaxMinor", "[TaxMinor] >= 0");
                    table.ForeignKey(
                        name: "FK_RefundLineTax_OrderTax_TenantId_OrderId_OrderTaxId",
                        columns: x => new { x.TenantId, x.OrderId, x.OrderTaxId },
                        principalSchema: "app",
                        principalTable: "OrderTax",
                        principalColumns: new[] { "TenantId", "OrderId", "Id" });
                    table.ForeignKey(
                        name: "FK_RefundLineTax_RefundLine_TenantId_RefundId_OrderLineId",
                        columns: x => new { x.TenantId, x.RefundId, x.OrderLineId },
                        principalSchema: "app",
                        principalTable: "RefundLine",
                        principalColumns: new[] { "TenantId", "RefundId", "OrderLineId" });
                    table.ForeignKey(
                        name: "FK_RefundLineTax_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_RefundLine_Quantity",
                schema: "app",
                table: "RefundLine",
                sql: "[Quantity] >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_RefundLineTax_TenantId_OrderId_OrderTaxId",
                schema: "app",
                table: "RefundLineTax",
                columns: new[] { "TenantId", "OrderId", "OrderTaxId" });

            TenantRls.AddTable(migrationBuilder, Schemas.App, "RefundLineTax");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            TenantRls.RemoveTable(migrationBuilder, Schemas.App, "RefundLineTax");

            migrationBuilder.DropTable(
                name: "RefundLineTax",
                schema: "app");

            migrationBuilder.DropCheckConstraint(
                name: "CK_RefundLine_Quantity",
                schema: "app",
                table: "RefundLine");

            migrationBuilder.DropColumn(
                name: "SentAtUtc",
                schema: "app",
                table: "Refund");

            migrationBuilder.AddCheckConstraint(
                name: "CK_RefundLine_Quantity",
                schema: "app",
                table: "RefundLine",
                sql: "[Quantity] >= 1");
        }
    }
}
