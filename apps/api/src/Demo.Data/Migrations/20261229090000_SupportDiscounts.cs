using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>Lets platform support give a discount: it has no staff member to name.</summary>
    public partial class SupportDiscounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_OrderDiscount_Kind",
                schema: "app",
                table: "OrderDiscount");

            migrationBuilder.AddCheckConstraint(
                name: "CK_OrderDiscount_Kind",
                schema: "app",
                table: "OrderDiscount",
                sql: "([Kind] = 'PromoCode' AND [Code] IS NOT NULL) OR ([Kind] = 'Comp' AND [Reason] IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_OrderDiscount_Kind",
                schema: "app",
                table: "OrderDiscount");

            migrationBuilder.AddCheckConstraint(
                name: "CK_OrderDiscount_Kind",
                schema: "app",
                table: "OrderDiscount",
                sql: "([Kind] = 'PromoCode' AND [Code] IS NOT NULL) OR ([Kind] = 'Comp' AND [Reason] IS NOT NULL AND [MembershipId] IS NOT NULL)");
        }
    }
}
