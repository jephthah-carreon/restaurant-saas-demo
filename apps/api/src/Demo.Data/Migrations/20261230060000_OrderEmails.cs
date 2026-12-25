using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>Says which order an email is about, so that erasing the customer finds it (D9.5 (4)).</summary>
    public partial class OrderEmails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "OrderId",
                schema: "ops",
                table: "OutgoingEmail",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_OutgoingEmail_TenantId_OrderId",
                schema: "ops",
                table: "OutgoingEmail",
                columns: new[] { "TenantId", "OrderId" },
                filter: "[OrderId] IS NOT NULL")
                .Annotation("SqlServer:Online", true);

            // Staff erase a customer with the tenant login, and the kept emails about their orders go too. Row-level security
            // keeps it to the tenant's own.
            migrationBuilder.Sql("GRANT DELETE ON [ops].[OutgoingEmail] TO [app_tenant_api];");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("REVOKE DELETE ON [ops].[OutgoingEmail] TO [app_tenant_api];");

            migrationBuilder.DropIndex(
                name: "IX_OutgoingEmail_TenantId_OrderId",
                schema: "ops",
                table: "OutgoingEmail");

            migrationBuilder.DropColumn(
                name: "OrderId",
                schema: "ops",
                table: "OutgoingEmail");
        }
    }
}
