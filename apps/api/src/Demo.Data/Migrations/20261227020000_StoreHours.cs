using System;
using Demo.Data.Migrating;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>Adds each store's weekly opening hours, and the closeout hour and time zone it had before the last change.</summary>
    public partial class StoreHours : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PreviousCloseoutHour",
                schema: "app",
                table: "Store",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PreviousTimeZone",
                schema: "app",
                table: "Store",
                type: "varchar(64)",
                unicode: false,
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "TradingDayChangesOn",
                schema: "app",
                table: "Store",
                type: "date",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "StoreOpeningPeriod",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Day = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    OpensAt = table.Column<TimeOnly>(type: "time(0)", precision: 0, nullable: false),
                    ClosesAt = table.Column<TimeOnly>(type: "time(0)", precision: 0, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoreOpeningPeriod", x => x.Id);
                    table.UniqueConstraint("AK_StoreOpeningPeriod_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_StoreOpeningPeriod_Store_TenantId_StoreId",
                        columns: x => new { x.TenantId, x.StoreId },
                        principalSchema: "app",
                        principalTable: "Store",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_StoreOpeningPeriod_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Store_CloseoutHour",
                schema: "app",
                table: "Store",
                sql: "[CloseoutHour] BETWEEN 0 AND 11");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Store_PreviousTradingDay",
                schema: "app",
                table: "Store",
                sql: "([PreviousTimeZone] IS NULL AND [PreviousCloseoutHour] IS NULL AND [TradingDayChangesOn] IS NULL) OR ([PreviousTimeZone] IS NOT NULL AND [PreviousCloseoutHour] IS NOT NULL AND [TradingDayChangesOn] IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_StoreOpeningPeriod_TenantId_StoreId_Day_OpensAt",
                schema: "app",
                table: "StoreOpeningPeriod",
                columns: new[] { "TenantId", "StoreId", "Day", "OpensAt" },
                unique: true);

            TenantRls.AddTable(migrationBuilder, Schemas.App, "StoreOpeningPeriod");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            TenantRls.RemoveTable(migrationBuilder, Schemas.App, "StoreOpeningPeriod");

            migrationBuilder.DropTable(
                name: "StoreOpeningPeriod",
                schema: "app");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Store_CloseoutHour",
                schema: "app",
                table: "Store");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Store_PreviousTradingDay",
                schema: "app",
                table: "Store");

            migrationBuilder.DropColumn(
                name: "PreviousCloseoutHour",
                schema: "app",
                table: "Store");

            migrationBuilder.DropColumn(
                name: "PreviousTimeZone",
                schema: "app",
                table: "Store");

            migrationBuilder.DropColumn(
                name: "TradingDayChangesOn",
                schema: "app",
                table: "Store");
        }
    }
}
