using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <inheritdoc />
    public partial class EndUserSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Platform staff lock a person, reset their MFA or sign them out everywhere: their open sessions in every tenant
            // end at once, through a named procedure like ops.EndTenantSessions (D6.5 (3)).
            migrationBuilder.Sql("""
                CREATE PROCEDURE ops.EndUserSessions @UserId uniqueidentifier, @EndedAtUtc datetime2
                AS
                SET NOCOUNT OFF;
                UPDATE s
                SET RevokedAtUtc = @EndedAtUtc
                FROM ops.UserSession AS s
                JOIN app.Membership AS m ON m.TenantId = s.TenantId AND m.Id = s.MembershipId
                WHERE m.UserId = @UserId AND s.RevokedAtUtc IS NULL AND s.ExpiresAtUtc > @EndedAtUtc;
                """);
            migrationBuilder.Sql("GRANT EXECUTE ON OBJECT::ops.EndUserSessions TO [app_platform_api];");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP PROCEDURE ops.EndUserSessions;");
        }
    }
}
