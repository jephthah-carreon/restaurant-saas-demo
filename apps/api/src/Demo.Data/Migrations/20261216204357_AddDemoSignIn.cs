using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDemoSignIn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsDemo",
                schema: "platform",
                table: "PlatformUser",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "DemoPersonaKey",
                schema: "app",
                table: "Membership",
                type: "varchar(32)",
                unicode: false,
                maxLength: 32,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Membership_TenantId_DemoPersonaKey",
                schema: "app",
                table: "Membership",
                columns: new[] { "TenantId", "DemoPersonaKey" },
                unique: true,
                filter: "[DemoPersonaKey] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Membership_TenantId_DemoPersonaKey",
                schema: "app",
                table: "Membership");

            migrationBuilder.DropColumn(
                name: "IsDemo",
                schema: "platform",
                table: "PlatformUser");

            migrationBuilder.DropColumn(
                name: "DemoPersonaKey",
                schema: "app",
                table: "Membership");
        }
    }
}
