using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <inheritdoc />
    public partial class DenyAccountSecretsToOtherLogins : Migration
    {
        // Restaurant accounts' password hashes, security stamps, authenticator keys and passkeys stay out of reach of the
        // platform and jobs logins, which read the identity schema; only the tenant login signs restaurant staff in. Queued
        // emails (live reset and invite links) and reset-link hashes stay out of the platform login's reach too: it reads the
        // ops schema across tenants, and only the tenant login and the jobs that send and purge them need them.
        private static readonly string[] _secretTables = ["UserToken", "UserPasskey"];
        private static readonly string[] _linkTables = ["OutgoingEmail", "PasswordReset"];
        private static readonly string[] _rolesWithoutAccountSecrets = ["app_platform_api", "app_jobs"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var role in _rolesWithoutAccountSecrets)
            {
                foreach (var table in _secretTables)
                {
                    migrationBuilder.Sql($"DENY SELECT, INSERT, UPDATE, DELETE ON [identity].[{table}] TO [{role}];");
                }

                migrationBuilder.Sql($"DENY SELECT ([PasswordHash], [SecurityStamp]), UPDATE ([PasswordHash], [SecurityStamp]) ON [identity].[User] TO [{role}];");
            }

            foreach (var table in _linkTables)
            {
                migrationBuilder.Sql($"DENY SELECT, INSERT, UPDATE, DELETE ON [ops].[{table}] TO [app_platform_api];");
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var role in _rolesWithoutAccountSecrets)
            {
                foreach (var table in _secretTables)
                {
                    migrationBuilder.Sql($"REVOKE SELECT, INSERT, UPDATE, DELETE ON [identity].[{table}] TO [{role}];");
                }

                migrationBuilder.Sql($"REVOKE SELECT ([PasswordHash], [SecurityStamp]), UPDATE ([PasswordHash], [SecurityStamp]) ON [identity].[User] TO [{role}];");
            }

            foreach (var table in _linkTables)
            {
                migrationBuilder.Sql($"REVOKE SELECT, INSERT, UPDATE, DELETE ON [ops].[{table}] TO [app_platform_api];");
            }
        }
    }
}
