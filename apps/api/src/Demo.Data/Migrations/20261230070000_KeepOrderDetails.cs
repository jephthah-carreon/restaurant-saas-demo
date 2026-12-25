using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>How many days a restaurant keeps its customers' details on orders, and the index that finds the older ones (D9.5 (5)).</summary>
    public partial class KeepOrderDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "KeepOrderDetailsDays",
                schema: "app",
                table: "TenantSettings",
                type: "int",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_TenantSettings_KeepOrderDetailsDays",
                schema: "app",
                table: "TenantSettings",
                sql: "[KeepOrderDetailsDays] BETWEEN 30 AND 3650");

            migrationBuilder.CreateIndex(
                name: "IX_Order_TenantId_PlacedAtUtc",
                schema: "app",
                table: "Order",
                columns: new[] { "TenantId", "PlacedAtUtc" },
                filter: "[DetailsErasedAtUtc] IS NULL")
                .Annotation("SqlServer:Include", new[] { "Status" })
                .Annotation("SqlServer:Online", true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_TenantSettings_KeepOrderDetailsDays",
                schema: "app",
                table: "TenantSettings");

            migrationBuilder.DropIndex(
                name: "IX_Order_TenantId_PlacedAtUtc",
                schema: "app",
                table: "Order");

            migrationBuilder.DropColumn(
                name: "KeepOrderDetailsDays",
                schema: "app",
                table: "TenantSettings");
        }
    }
}
