using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>The preset image an item shows when it has no photo of its own.</summary>
    public partial class PresetImages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PresetImageKey",
                schema: "app",
                table: "MenuItem",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_MenuItem_OneImage",
                schema: "app",
                table: "MenuItem",
                sql: "[ImageId] IS NULL OR [PresetImageKey] IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_MenuItem_OneImage",
                schema: "app",
                table: "MenuItem");

            migrationBuilder.DropColumn(
                name: "PresetImageKey",
                schema: "app",
                table: "MenuItem");
        }
    }
}
