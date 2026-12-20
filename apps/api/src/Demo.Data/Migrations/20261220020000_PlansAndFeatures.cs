using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <inheritdoc />
    public partial class PlansAndFeatures : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Plan",
                schema: "platform",
                columns: table => new
                {
                    Key = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    MaxStores = table.Column<int>(type: "int", nullable: false),
                    MaxStaff = table.Column<int>(type: "int", nullable: false),
                    MaxDevices = table.Column<int>(type: "int", nullable: false),
                },
                constraints: table => table.PrimaryKey("PK_Plan", plan => plan.Key));

            // Before the tenants' column, whose foreign key needs the standard plan.
            migrationBuilder.Sql("""
                INSERT INTO platform.[Plan] ([Key], Name, SortOrder, MaxStores, MaxStaff, MaxDevices)
                VALUES ('starter', N'Starter', 1, 1, 10, 2),
                       ('standard', N'Standard', 2, 5, 25, 10),
                       ('business', N'Business', 3, 25, 250, 100);
                """);

            migrationBuilder.AddColumn<string>(
                name: "DisabledFeatures",
                schema: "platform",
                table: "Tenant",
                type: "nvarchar(max)",
                nullable: false,
                defaultValueSql: "N'[]'");

            migrationBuilder.AddColumn<string>(
                name: "PlanKey",
                schema: "platform",
                table: "Tenant",
                type: "varchar(32)",
                unicode: false,
                maxLength: 32,
                nullable: false,
                defaultValue: "standard");

            migrationBuilder.CreateIndex(
                name: "IX_Tenant_PlanKey",
                schema: "platform",
                table: "Tenant",
                column: "PlanKey");

            migrationBuilder.AddForeignKey(
                name: "FK_Tenant_Plan_PlanKey",
                schema: "platform",
                table: "Tenant",
                column: "PlanKey",
                principalSchema: "platform",
                principalTable: "Plan",
                principalColumn: "Key");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Tenant_Plan_PlanKey",
                schema: "platform",
                table: "Tenant");

            migrationBuilder.DropTable(
                name: "Plan",
                schema: "platform");

            migrationBuilder.DropIndex(
                name: "IX_Tenant_PlanKey",
                schema: "platform",
                table: "Tenant");

            migrationBuilder.DropColumn(
                name: "DisabledFeatures",
                schema: "platform",
                table: "Tenant");

            migrationBuilder.DropColumn(
                name: "PlanKey",
                schema: "platform",
                table: "Tenant");
        }
    }
}
