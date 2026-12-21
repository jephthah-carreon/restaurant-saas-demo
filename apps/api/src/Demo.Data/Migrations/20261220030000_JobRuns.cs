using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <inheritdoc />
    public partial class JobRuns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "JobRun",
                schema: "ops",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Job = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: false),
                    StartedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    IntervalSeconds = table.Column<int>(type: "int", nullable: false),
                    EndedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Status = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    Error = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                },
                constraints: table => table.PrimaryKey("PK_JobRun", run => run.Id));

            migrationBuilder.CreateIndex(
                name: "IX_JobRun_Job_StartedAtUtc",
                schema: "ops",
                table: "JobRun",
                columns: new[] { "Job", "StartedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_JobRun_Problems",
                schema: "ops",
                table: "JobRun",
                column: "StartedAtUtc",
                filter: "[Status] IN ('Failed', 'Stopped')");

            // The platform login may not read queued emails, which hold live links; the health page only needs how many there are.
            migrationBuilder.Sql("CREATE VIEW ops.OutgoingEmailState AS SELECT [Status], [CreatedAtUtc] FROM ops.OutgoingEmail;");

            // The health page lists the applied migrations.
            migrationBuilder.Sql("GRANT SELECT ON OBJECT::dbo.__EFMigrationsHistory TO [app_platform_api];");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("REVOKE SELECT ON OBJECT::dbo.__EFMigrationsHistory FROM [app_platform_api];");
            migrationBuilder.Sql("DROP VIEW ops.OutgoingEmailState;");

            migrationBuilder.DropTable(
                name: "JobRun",
                schema: "ops");
        }
    }
}
