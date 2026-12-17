using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <inheritdoc />
    public partial class LetPlatformLoginAddAuditEntries : Migration
    {
        // Platform staff's own actions go on the platform chain (D1.2l, D5.3): the platform login may add audit entries, and,
        // like every login, never change or remove them. Only the audit log itself, not the whole audit schema.
        private const string AuditLog = "[audit].[AuditLog]";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder) =>
            migrationBuilder.Sql($"GRANT INSERT ON {AuditLog} TO [app_platform_api];");

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            migrationBuilder.Sql($"REVOKE INSERT ON {AuditLog} TO [app_platform_api];");
    }
}
