using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>Lets the list of customers go by who ordered last (D9.5 (1)).</summary>
    public partial class CustomerList : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Customer_TenantId_LastOrderAtUtc_Id",
                schema: "app",
                table: "Customer",
                columns: new[] { "TenantId", "LastOrderAtUtc", "Id" })
                .Annotation("SqlServer:Online", true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Customer_TenantId_LastOrderAtUtc_Id",
                schema: "app",
                table: "Customer");
        }
    }
}
