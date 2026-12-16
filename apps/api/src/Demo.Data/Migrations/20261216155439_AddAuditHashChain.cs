using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddAuditHashChain : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte>(
                name: "ChainVersion",
                schema: "audit",
                table: "AuditLog",
                type: "tinyint",
                nullable: false,
                defaultValue: (byte)0);

            migrationBuilder.AddColumn<byte[]>(
                name: "Hash",
                schema: "audit",
                table: "AuditLog",
                type: "binary(32)",
                fixedLength: true,
                maxLength: 32,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddColumn<string>(
                name: "KeyId",
                schema: "audit",
                table: "AuditLog",
                type: "varchar(32)",
                unicode: false,
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<byte[]>(
                name: "PrevHash",
                schema: "audit",
                table: "AuditLog",
                type: "binary(32)",
                fixedLength: true,
                maxLength: 32,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddColumn<long>(
                name: "Seq",
                schema: "audit",
                table: "AuditLog",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.CreateIndex(
                name: "IX_AuditLog_TenantId_Seq",
                schema: "audit",
                table: "AuditLog",
                columns: new[] { "TenantId", "Seq" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AuditLog_TenantId_Seq",
                schema: "audit",
                table: "AuditLog");

            migrationBuilder.DropColumn(
                name: "ChainVersion",
                schema: "audit",
                table: "AuditLog");

            migrationBuilder.DropColumn(
                name: "Hash",
                schema: "audit",
                table: "AuditLog");

            migrationBuilder.DropColumn(
                name: "KeyId",
                schema: "audit",
                table: "AuditLog");

            migrationBuilder.DropColumn(
                name: "PrevHash",
                schema: "audit",
                table: "AuditLog");

            migrationBuilder.DropColumn(
                name: "Seq",
                schema: "audit",
                table: "AuditLog");
        }
    }
}
