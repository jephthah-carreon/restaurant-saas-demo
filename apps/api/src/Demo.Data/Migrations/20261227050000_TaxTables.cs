using System;
using Demo.Data.Migrating;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>Each store's tax profile and the taxes it charges, by date (M3-F1), under the tenant row-level security policy.</summary>
    public partial class TaxTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TaxProfile",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TaxIdLabel = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    TaxId = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    ReceiptTitle = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaxProfile", x => x.Id);
                    table.UniqueConstraint("AK_TaxProfile_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_TaxProfile_TenantId_StoreId", x => new { x.TenantId, x.StoreId });
                    table.ForeignKey(
                        name: "FK_TaxProfile_Store_TenantId_StoreId",
                        columns: x => new { x.TenantId, x.StoreId },
                        principalSchema: "app",
                        principalTable: "Store",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_TaxProfile_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "TaxComponent",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Rate = table.Column<decimal>(type: "decimal(7,6)", precision: 7, scale: 6, nullable: false),
                    AppliesTo = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    EffectiveUntil = table.Column<DateOnly>(type: "date", nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    SourceUrl = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                    CheckedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaxComponent", x => x.Id);
                    table.UniqueConstraint("AK_TaxComponent_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_TaxComponent_EffectiveUntil", "[EffectiveUntil] > [EffectiveFrom]");
                    table.CheckConstraint("CK_TaxComponent_Rate", "[Rate] BETWEEN 0 AND 1");
                    table.ForeignKey(
                        name: "FK_TaxComponent_TaxProfile_TenantId_StoreId",
                        columns: x => new { x.TenantId, x.StoreId },
                        principalSchema: "app",
                        principalTable: "TaxProfile",
                        principalColumns: new[] { "TenantId", "StoreId" });
                    table.ForeignKey(
                        name: "FK_TaxComponent_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_TaxComponent_TenantId_StoreId_Code_EffectiveFrom",
                schema: "app",
                table: "TaxComponent",
                columns: new[] { "TenantId", "StoreId", "Code", "EffectiveFrom" },
                unique: true);

            TenantRls.AddTable(migrationBuilder, Schemas.App, "TaxProfile");
            TenantRls.AddTable(migrationBuilder, Schemas.App, "TaxComponent");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            TenantRls.RemoveTable(migrationBuilder, Schemas.App, "TaxProfile");
            TenantRls.RemoveTable(migrationBuilder, Schemas.App, "TaxComponent");

            migrationBuilder.DropTable(
                name: "TaxComponent",
                schema: "app");

            migrationBuilder.DropTable(
                name: "TaxProfile",
                schema: "app");
        }
    }
}
