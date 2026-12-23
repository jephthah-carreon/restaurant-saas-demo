using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>An order keeps what its receipt says.</summary>
    public partial class OrderReceipt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ReceiptTitle",
                schema: "app",
                table: "Order",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TaxId",
                schema: "app",
                table: "Order",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TaxIdLabel",
                schema: "app",
                table: "Order",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ReceiptTitle",
                schema: "app",
                table: "Order");

            migrationBuilder.DropColumn(
                name: "TaxId",
                schema: "app",
                table: "Order");

            migrationBuilder.DropColumn(
                name: "TaxIdLabel",
                schema: "app",
                table: "Order");
        }
    }
}
