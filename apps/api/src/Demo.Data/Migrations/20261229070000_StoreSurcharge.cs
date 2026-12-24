using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>The day or holiday surcharge in a store's payment settings (D10.5).</summary>
    public partial class StoreSurcharge : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SurchargeDates",
                schema: "app",
                table: "StorePaymentSettings",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "SurchargeName",
                schema: "app",
                table: "StorePaymentSettings",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "SurchargeOnSundays",
                schema: "app",
                table: "StorePaymentSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "SurchargePercent",
                schema: "app",
                table: "StorePaymentSettings",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SurchargeDates",
                schema: "app",
                table: "StorePaymentSettings");

            migrationBuilder.DropColumn(
                name: "SurchargeName",
                schema: "app",
                table: "StorePaymentSettings");

            migrationBuilder.DropColumn(
                name: "SurchargeOnSundays",
                schema: "app",
                table: "StorePaymentSettings");

            migrationBuilder.DropColumn(
                name: "SurchargePercent",
                schema: "app",
                table: "StorePaymentSettings");
        }
    }
}
