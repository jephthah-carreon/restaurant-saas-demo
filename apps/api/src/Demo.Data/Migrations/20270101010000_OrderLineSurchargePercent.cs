using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>The percent a surcharge line is, so that a later discount can work it out again (D10.5).</summary>
    public partial class OrderLineSurchargePercent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "SurchargePercent",
                schema: "app",
                table: "OrderLine",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_OrderLine_SurchargePercent",
                schema: "app",
                table: "OrderLine",
                sql: "[SurchargePercent] IS NULL OR ([Kind] = 'Surcharge' AND [SurchargePercent] > 0)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_OrderLine_SurchargePercent",
                schema: "app",
                table: "OrderLine");

            migrationBuilder.DropColumn(
                name: "SurchargePercent",
                schema: "app",
                table: "OrderLine");
        }
    }
}
