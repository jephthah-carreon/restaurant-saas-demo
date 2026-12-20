using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <inheritdoc />
    public partial class StoreTaxMarket : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "TaxMarket",
                schema: "app",
                table: "Store",
                type: "varchar(32)",
                unicode: false,
                maxLength: 32,
                nullable: false,
                defaultValue: "US");

            migrationBuilder.Sql("""
                UPDATE store SET TaxMarket = tenant.Market
                FROM app.Store AS store
                JOIN platform.Tenant AS tenant ON tenant.Id = store.TenantId;
                """);

            // The column needs no default once filled: the app always sets it.
            migrationBuilder.AlterColumn<string>(
                name: "TaxMarket",
                schema: "app",
                table: "Store",
                type: "varchar(32)",
                unicode: false,
                maxLength: 32,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "varchar(32)",
                oldUnicode: false,
                oldMaxLength: 32,
                oldDefaultValue: "US");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TaxMarket",
                schema: "app",
                table: "Store");
        }
    }
}
