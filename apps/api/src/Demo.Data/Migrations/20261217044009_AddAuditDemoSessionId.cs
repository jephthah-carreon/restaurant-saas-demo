using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddAuditDemoSessionId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "DemoSessionId",
                schema: "audit",
                table: "AuditLog",
                type: "uniqueidentifier",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Version 2 hashes cover this column: dropping it would leave those entries unverifiable for good.
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM audit.AuditLog WHERE ChainVersion >= 2)
                    THROW 50000, N'audit.AuditLog has version 2 entries, whose hashes cover DemoSessionId; it can''t be dropped.', 1;
                """);

            migrationBuilder.DropColumn(
                name: "DemoSessionId",
                schema: "audit",
                table: "AuditLog");
        }
    }
}
