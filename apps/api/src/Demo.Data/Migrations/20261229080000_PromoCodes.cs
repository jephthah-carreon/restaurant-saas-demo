using System;
using Demo.Data.Migrating;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>Promo codes, and which one an order's discount came from.</summary>
    public partial class PromoCodes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "PromoCodeId",
                schema: "app",
                table: "OrderDiscount",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PromoCode",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    Percent = table.Column<int>(type: "int", nullable: true),
                    AmountMinor = table.Column<long>(type: "bigint", nullable: true),
                    Currency = table.Column<string>(type: "char(3)", unicode: false, fixedLength: true, maxLength: 3, nullable: false),
                    MinimumMinor = table.Column<long>(type: "bigint", nullable: true),
                    StartsOn = table.Column<DateOnly>(type: "date", nullable: true),
                    EndsOn = table.Column<DateOnly>(type: "date", nullable: true),
                    MaxUses = table.Column<int>(type: "int", nullable: true),
                    ArchivedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PromoCode", x => x.Id);
                    table.UniqueConstraint("AK_PromoCode_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_PromoCode_Dates", "[EndsOn] >= [StartsOn]");
                    table.CheckConstraint("CK_PromoCode_Discount", "([Percent] IS NOT NULL AND [AmountMinor] IS NULL AND [Percent] BETWEEN 1 AND 99) OR ([Percent] IS NULL AND [AmountMinor] IS NOT NULL AND [AmountMinor] BETWEEN 1 AND 75000)");
                    table.CheckConstraint("CK_PromoCode_Limits", "[MinimumMinor] >= 1 AND [MaxUses] >= 1");
                    table.ForeignKey(
                        name: "FK_PromoCode_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_OrderDiscount_TenantId_PromoCodeId",
                schema: "app",
                table: "OrderDiscount",
                columns: new[] { "TenantId", "PromoCodeId" });

            migrationBuilder.CreateIndex(
                name: "IX_PromoCode_TenantId_Code",
                schema: "app",
                table: "PromoCode",
                columns: new[] { "TenantId", "Code" },
                unique: true,
                filter: "[ArchivedAtUtc] IS NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_OrderDiscount_PromoCode_TenantId_PromoCodeId",
                schema: "app",
                table: "OrderDiscount",
                columns: new[] { "TenantId", "PromoCodeId" },
                principalSchema: "app",
                principalTable: "PromoCode",
                principalColumns: new[] { "TenantId", "Id" });

            TenantRls.AddTable(migrationBuilder, Schemas.App, "PromoCode");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            TenantRls.RemoveTable(migrationBuilder, Schemas.App, "PromoCode");

            migrationBuilder.DropForeignKey(
                name: "FK_OrderDiscount_PromoCode_TenantId_PromoCodeId",
                schema: "app",
                table: "OrderDiscount");

            migrationBuilder.DropTable(
                name: "PromoCode",
                schema: "app");

            migrationBuilder.DropIndex(
                name: "IX_OrderDiscount_TenantId_PromoCodeId",
                schema: "app",
                table: "OrderDiscount");

            migrationBuilder.DropColumn(
                name: "PromoCodeId",
                schema: "app",
                table: "OrderDiscount");
        }
    }
}
