using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>The confirmation email has its own link to the order.</summary>
    public partial class OrderEmailToken : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte[]>(
                name: "EmailTokenHash",
                schema: "app",
                table: "Order",
                type: "binary(32)",
                fixedLength: true,
                maxLength: 32,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Order_TenantId_EmailTokenHash",
                schema: "app",
                table: "Order",
                columns: new[] { "TenantId", "EmailTokenHash" },
                unique: true,
                filter: "[EmailTokenHash] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Order_TenantId_EmailTokenHash",
                schema: "app",
                table: "Order");

            migrationBuilder.DropColumn(
                name: "EmailTokenHash",
                schema: "app",
                table: "Order");
        }
    }
}
