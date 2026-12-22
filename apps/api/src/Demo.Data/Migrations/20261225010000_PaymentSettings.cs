using System;
using Demo.Data.Migrating;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>The platform payment accounts by market and each store's payment settings (M2-D2), the settings under the tenant row-level security policy.</summary>
    public partial class PaymentSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PaymentAccount",
                schema: "platform",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Market = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    Provider = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    ProviderAccountId = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    Mode = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    Currency = table.Column<string>(type: "char(3)", unicode: false, fixedLength: true, maxLength: 3, nullable: false),
                    ApiVersion = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    SecretKeyRef = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: false),
                    WebhookSecretRef = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentAccount", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "StorePaymentSettings",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WebCard = table.Column<bool>(type: "bit", nullable: false),
                    WebWallets = table.Column<bool>(type: "bit", nullable: false),
                    PosCash = table.Column<bool>(type: "bit", nullable: false),
                    PosCard = table.Column<bool>(type: "bit", nullable: false),
                    KioskCard = table.Column<bool>(type: "bit", nullable: false),
                    TipsEnabled = table.Column<bool>(type: "bit", nullable: false),
                    TipPercentages = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    SurchargeBasisPoints = table.Column<int>(type: "int", nullable: false),
                    DeliveryFeeMinor = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StorePaymentSettings", x => x.Id);
                    table.UniqueConstraint("AK_StorePaymentSettings_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_StorePaymentSettings_Store_TenantId_StoreId",
                        columns: x => new { x.TenantId, x.StoreId },
                        principalSchema: "app",
                        principalTable: "Store",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_StorePaymentSettings_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAccount_Market",
                schema: "platform",
                table: "PaymentAccount",
                column: "Market",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StorePaymentSettings_TenantId_StoreId",
                schema: "app",
                table: "StorePaymentSettings",
                columns: new[] { "TenantId", "StoreId" },
                unique: true);

            migrationBuilder.Sql("""
                INSERT INTO platform.PaymentAccount (Id, Market, Provider, ProviderAccountId, Mode, Currency, ApiVersion, SecretKeyRef, WebhookSecretRef)
                VALUES ('5f0e6a52-6c1d-4b8e-9d0a-3b5d1c2a7e01', 'US', 'Stripe', 'acct_demo_us', 'Test', 'USD', '2026-11-18.endive',
                        'Payments:Stripe:US:SecretKey', 'Payments:Stripe:US:WebhookSecret'),
                       ('5f0e6a52-6c1d-4b8e-9d0a-3b5d1c2a7e02', 'AU', 'Stripe', 'acct_demo_au', 'Test', 'AUD', '2026-11-18.endive',
                        'Payments:Stripe:AU:SecretKey', 'Payments:Stripe:AU:WebhookSecret');
                """);

            TenantRls.AddTable(migrationBuilder, Schemas.App, "StorePaymentSettings");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            TenantRls.RemoveTable(migrationBuilder, Schemas.App, "StorePaymentSettings");

            migrationBuilder.DropTable(
                name: "PaymentAccount",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "StorePaymentSettings",
                schema: "app");
        }
    }
}
