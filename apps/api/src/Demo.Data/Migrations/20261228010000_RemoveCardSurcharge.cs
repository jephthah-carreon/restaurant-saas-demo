using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>Drops the card surcharge: no market adds one (D10.5).</summary>
    public partial class RemoveCardSurcharge : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SurchargeBasisPoints",
                schema: "app",
                table: "StorePaymentSettings");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SurchargeBasisPoints",
                schema: "app",
                table: "StorePaymentSettings",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }
    }
}
