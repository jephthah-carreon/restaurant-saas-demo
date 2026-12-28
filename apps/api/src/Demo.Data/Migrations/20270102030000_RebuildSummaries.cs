using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>
    /// The tax view counts differently since TaxableInPart, but no order changed, so nothing would build the summaries again.
    /// Without its mark the next run builds every day. With a million orders that takes minutes.
    /// </summary>
    public partial class RebuildSummaries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE [rpt].[SummaryProgress] SET [Watermark] = 0x0000000000000000;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The summaries are right with either version of this migration.
        }
    }
}
