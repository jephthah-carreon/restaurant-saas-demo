using System;
using Demo.Data.Migrating;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>Orders with their lines, taxes, discounts, history, payments, refunds and deliveries, and the customers who placed them.</summary>
    public partial class Orders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Customer",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    EmailHash = table.Column<byte[]>(type: "binary(32)", fixedLength: true, maxLength: 32, nullable: true),
                    Phone = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    MarketingConsent = table.Column<bool>(type: "bit", nullable: false),
                    FirstOrderAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastOrderAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    OrderCount = table.Column<int>(type: "int", nullable: false),
                    ErasedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Customer", x => x.Id);
                    table.UniqueConstraint("AK_Customer_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_Customer_OrderCount", "[OrderCount] >= 0");
                    table.ForeignKey(
                        name: "FK_Customer_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Order",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Number = table.Column<int>(type: "int", nullable: false),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    LocalHour = table.Column<int>(type: "int", nullable: false),
                    PlacedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Source = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    Type = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    ExternalSource = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: true),
                    ExternalId = table.Column<string>(type: "varchar(200)", unicode: false, maxLength: 200, nullable: true),
                    MenuId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CustomerName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    CustomerEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    CustomerPhone = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    TableNumber = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    PickupAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AddressLine1 = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    AddressLine2 = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    AddressCity = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    AddressRegion = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    AddressPostalCode = table.Column<string>(type: "nvarchar(12)", maxLength: 12, nullable: true),
                    AddressLatitude = table.Column<decimal>(type: "decimal(9,6)", precision: 9, scale: 6, nullable: true),
                    AddressLongitude = table.Column<decimal>(type: "decimal(9,6)", precision: 9, scale: 6, nullable: true),
                    Instructions = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    DetailsErasedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Currency = table.Column<string>(type: "char(3)", unicode: false, fixedLength: true, maxLength: 3, nullable: false),
                    PricesIncludeTax = table.Column<bool>(type: "bit", nullable: false),
                    SubtotalMinor = table.Column<long>(type: "bigint", nullable: false),
                    ChargesMinor = table.Column<long>(type: "bigint", nullable: false),
                    DiscountMinor = table.Column<long>(type: "bigint", nullable: false),
                    TaxMinor = table.Column<long>(type: "bigint", nullable: false),
                    TipMinor = table.Column<long>(type: "bigint", nullable: false),
                    TotalMinor = table.Column<long>(type: "bigint", nullable: false),
                    RefundedMinor = table.Column<long>(type: "bigint", nullable: false),
                    DeliveryCostMinor = table.Column<long>(type: "bigint", nullable: true),
                    ChannelCommissionMinor = table.Column<long>(type: "bigint", nullable: true),
                    Status = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    PaymentStatus = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    CreatedByMembershipId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DeviceId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DemoSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TrackingTokenHash = table.Column<byte[]>(type: "binary(32)", fixedLength: true, maxLength: 32, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Order", x => x.Id);
                    table.UniqueConstraint("AK_Order_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_Order_Address", "[Type] <> 'Delivery' OR [AddressLine1] IS NOT NULL OR [DetailsErasedAtUtc] IS NOT NULL");
                    table.CheckConstraint("CK_Order_Amounts", "[SubtotalMinor] >= 0 AND [ChargesMinor] >= 0 AND [TaxMinor] >= 0 AND [TipMinor] >= 0 AND [TotalMinor] >= 0");
                    table.CheckConstraint("CK_Order_DiscountMinor", "[DiscountMinor] BETWEEN 0 AND [SubtotalMinor] + [ChargesMinor]");
                    table.CheckConstraint("CK_Order_External", "([ExternalSource] IS NULL AND [ExternalId] IS NULL) OR ([ExternalSource] IS NOT NULL AND [ExternalId] IS NOT NULL)");
                    table.CheckConstraint("CK_Order_LocalHour", "[LocalHour] BETWEEN 0 AND 23");
                    table.CheckConstraint("CK_Order_Number", "[Number] >= 1");
                    table.CheckConstraint("CK_Order_PickupAtUtc", "[PickupAtUtc] IS NULL OR [Type] = 'Pickup'");
                    table.CheckConstraint("CK_Order_RefundedMinor", "[RefundedMinor] BETWEEN 0 AND [TotalMinor]");
                    table.CheckConstraint("CK_Order_TableNumber", "[TableNumber] IS NULL OR [Type] = 'DineIn'");
                    table.CheckConstraint("CK_Order_Total", "[TotalMinor] = [SubtotalMinor] + [ChargesMinor] - [DiscountMinor] + [TipMinor] + CASE WHEN [PricesIncludeTax] = 1 THEN 0 ELSE [TaxMinor] END");
                    table.ForeignKey(
                        name: "FK_Order_Customer_TenantId_CustomerId",
                        columns: x => new { x.TenantId, x.CustomerId },
                        principalSchema: "app",
                        principalTable: "Customer",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_Order_Device_TenantId_DeviceId",
                        columns: x => new { x.TenantId, x.DeviceId },
                        principalSchema: "app",
                        principalTable: "Device",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_Order_Membership_TenantId_CreatedByMembershipId",
                        columns: x => new { x.TenantId, x.CreatedByMembershipId },
                        principalSchema: "app",
                        principalTable: "Membership",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_Order_Menu_TenantId_MenuId",
                        columns: x => new { x.TenantId, x.MenuId },
                        principalSchema: "app",
                        principalTable: "Menu",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_Order_Store_TenantId_StoreId",
                        columns: x => new { x.TenantId, x.StoreId },
                        principalSchema: "app",
                        principalTable: "Store",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_Order_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "DeliveryJob",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Provider = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    ExternalId = table.Column<string>(type: "varchar(200)", unicode: false, maxLength: 200, nullable: true),
                    Status = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    QuotedFeeMinor = table.Column<long>(type: "bigint", nullable: true),
                    ActualFeeMinor = table.Column<long>(type: "bigint", nullable: true),
                    TrackingUrl = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CourierName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    CourierPhone = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    OutAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeliveredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeliveryJob", x => x.Id);
                    table.UniqueConstraint("AK_DeliveryJob_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_DeliveryJob_Fees", "[QuotedFeeMinor] >= 0 AND [ActualFeeMinor] >= 0");
                    table.ForeignKey(
                        name: "FK_DeliveryJob_Order_TenantId_OrderId",
                        columns: x => new { x.TenantId, x.OrderId },
                        principalSchema: "app",
                        principalTable: "Order",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_DeliveryJob_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "OrderDiscount",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    Code = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    AmountMinor = table.Column<long>(type: "bigint", nullable: false),
                    MembershipId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderDiscount", x => x.Id);
                    table.UniqueConstraint("AK_OrderDiscount_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_OrderDiscount_AmountMinor", "[AmountMinor] >= 0");
                    table.CheckConstraint("CK_OrderDiscount_Kind", "([Kind] = 'PromoCode' AND [Code] IS NOT NULL) OR ([Kind] = 'Comp' AND [Reason] IS NOT NULL AND [MembershipId] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_OrderDiscount_Membership_TenantId_MembershipId",
                        columns: x => new { x.TenantId, x.MembershipId },
                        principalSchema: "app",
                        principalTable: "Membership",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_OrderDiscount_Order_TenantId_OrderId",
                        columns: x => new { x.TenantId, x.OrderId },
                        principalSchema: "app",
                        principalTable: "Order",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_OrderDiscount_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "OrderLine",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    ParentLineId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    MenuItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    UnitPriceMinor = table.Column<long>(type: "bigint", nullable: false),
                    TotalMinor = table.Column<long>(type: "bigint", nullable: false),
                    DiscountMinor = table.Column<long>(type: "bigint", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderLine", x => x.Id);
                    table.UniqueConstraint("AK_OrderLine_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_OrderLine_TenantId_OrderId_Id", x => new { x.TenantId, x.OrderId, x.Id });
                    table.CheckConstraint("CK_OrderLine_DiscountMinor", "[DiscountMinor] BETWEEN 0 AND [TotalMinor]");
                    table.CheckConstraint("CK_OrderLine_MenuItemId", "[MenuItemId] IS NOT NULL OR [Kind] NOT IN ('Item', 'ComboPart')");
                    table.CheckConstraint("CK_OrderLine_ParentLineId", "([Kind] = 'ComboPart' AND [ParentLineId] IS NOT NULL) OR ([Kind] <> 'ComboPart' AND [ParentLineId] IS NULL)");
                    table.CheckConstraint("CK_OrderLine_Quantity", "[Quantity] >= 1");
                    table.CheckConstraint("CK_OrderLine_TotalMinor", "[UnitPriceMinor] >= 0 AND [TotalMinor] = [UnitPriceMinor] * [Quantity]");
                    table.ForeignKey(
                        name: "FK_OrderLine_MenuItem_TenantId_MenuItemId",
                        columns: x => new { x.TenantId, x.MenuItemId },
                        principalSchema: "app",
                        principalTable: "MenuItem",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_OrderLine_OrderLine_TenantId_OrderId_ParentLineId",
                        columns: x => new { x.TenantId, x.OrderId, x.ParentLineId },
                        principalSchema: "app",
                        principalTable: "OrderLine",
                        principalColumns: new[] { "TenantId", "OrderId", "Id" });
                    table.ForeignKey(
                        name: "FK_OrderLine_Order_TenantId_OrderId",
                        columns: x => new { x.TenantId, x.OrderId },
                        principalSchema: "app",
                        principalTable: "Order",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_OrderLine_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "OrderStatusChange",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    From = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: true),
                    To = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    AtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ActorType = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    ActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderStatusChange", x => x.Id);
                    table.UniqueConstraint("AK_OrderStatusChange_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_OrderStatusChange_Order_TenantId_OrderId",
                        columns: x => new { x.TenantId, x.OrderId },
                        principalSchema: "app",
                        principalTable: "Order",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_OrderStatusChange_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "OrderTax",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Rate = table.Column<decimal>(type: "decimal(7,6)", precision: 7, scale: 6, nullable: false),
                    TaxableMinor = table.Column<long>(type: "bigint", nullable: false),
                    TaxMinor = table.Column<long>(type: "bigint", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderTax", x => x.Id);
                    table.UniqueConstraint("AK_OrderTax_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_OrderTax_TenantId_OrderId_Id", x => new { x.TenantId, x.OrderId, x.Id });
                    table.CheckConstraint("CK_OrderTax_Amounts", "[TaxableMinor] >= 0 AND [TaxMinor] >= 0");
                    table.CheckConstraint("CK_OrderTax_Rate", "[Rate] BETWEEN 0 AND 1");
                    table.ForeignKey(
                        name: "FK_OrderTax_Order_TenantId_OrderId",
                        columns: x => new { x.TenantId, x.OrderId },
                        principalSchema: "app",
                        principalTable: "Order",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_OrderTax_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Payment",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Provider = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    ProviderPaymentId = table.Column<string>(type: "varchar(200)", unicode: false, maxLength: 200, nullable: true),
                    AmountMinor = table.Column<long>(type: "bigint", nullable: false),
                    Status = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    Method = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: true),
                    CardBrand = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: true),
                    CardLast4 = table.Column<string>(type: "char(4)", unicode: false, fixedLength: true, maxLength: 4, nullable: true),
                    PaidAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Payment", x => x.Id);
                    table.UniqueConstraint("AK_Payment_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_Payment_TenantId_OrderId_Id", x => new { x.TenantId, x.OrderId, x.Id });
                    table.CheckConstraint("CK_Payment_AmountMinor", "[AmountMinor] >= 0");
                    table.ForeignKey(
                        name: "FK_Payment_Order_TenantId_OrderId",
                        columns: x => new { x.TenantId, x.OrderId },
                        principalSchema: "app",
                        principalTable: "Order",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_Payment_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "OrderLineOption",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderLineId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ModifierOptionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    PriceMinor = table.Column<long>(type: "bigint", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderLineOption", x => x.Id);
                    table.UniqueConstraint("AK_OrderLineOption_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_OrderLineOption_PriceMinor", "[PriceMinor] >= 0");
                    table.ForeignKey(
                        name: "FK_OrderLineOption_ModifierOption_TenantId_ModifierOptionId",
                        columns: x => new { x.TenantId, x.ModifierOptionId },
                        principalSchema: "app",
                        principalTable: "ModifierOption",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_OrderLineOption_OrderLine_TenantId_OrderLineId",
                        columns: x => new { x.TenantId, x.OrderLineId },
                        principalSchema: "app",
                        principalTable: "OrderLine",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_OrderLineOption_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "OrderLineTax",
                schema: "app",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderLineId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderTaxId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TaxableMinor = table.Column<long>(type: "bigint", nullable: false),
                    TaxMinor = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderLineTax", x => new { x.TenantId, x.OrderLineId, x.OrderTaxId });
                    table.CheckConstraint("CK_OrderLineTax_Amounts", "[TaxableMinor] >= 0 AND [TaxMinor] >= 0");
                    table.ForeignKey(
                        name: "FK_OrderLineTax_OrderLine_TenantId_OrderId_OrderLineId",
                        columns: x => new { x.TenantId, x.OrderId, x.OrderLineId },
                        principalSchema: "app",
                        principalTable: "OrderLine",
                        principalColumns: new[] { "TenantId", "OrderId", "Id" });
                    table.ForeignKey(
                        name: "FK_OrderLineTax_OrderTax_TenantId_OrderId_OrderTaxId",
                        columns: x => new { x.TenantId, x.OrderId, x.OrderTaxId },
                        principalSchema: "app",
                        principalTable: "OrderTax",
                        principalColumns: new[] { "TenantId", "OrderId", "Id" });
                    table.ForeignKey(
                        name: "FK_OrderLineTax_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Refund",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PaymentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProviderRefundId = table.Column<string>(type: "varchar(200)", unicode: false, maxLength: 200, nullable: true),
                    AmountMinor = table.Column<long>(type: "bigint", nullable: false),
                    TipMinor = table.Column<long>(type: "bigint", nullable: false),
                    TaxMinor = table.Column<long>(type: "bigint", nullable: false),
                    Status = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    Reason = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Refund", x => x.Id);
                    table.UniqueConstraint("AK_Refund_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_Refund_TenantId_OrderId_Id", x => new { x.TenantId, x.OrderId, x.Id });
                    table.CheckConstraint("CK_Refund_Amounts", "[AmountMinor] > 0 AND [TipMinor] >= 0 AND [TaxMinor] >= 0 AND [TipMinor] + [TaxMinor] <= [AmountMinor]");
                    table.ForeignKey(
                        name: "FK_Refund_Order_TenantId_OrderId",
                        columns: x => new { x.TenantId, x.OrderId },
                        principalSchema: "app",
                        principalTable: "Order",
                        principalColumns: new[] { "TenantId", "Id" });
                    table.ForeignKey(
                        name: "FK_Refund_Payment_TenantId_OrderId_PaymentId",
                        columns: x => new { x.TenantId, x.OrderId, x.PaymentId },
                        principalSchema: "app",
                        principalTable: "Payment",
                        principalColumns: new[] { "TenantId", "OrderId", "Id" });
                    table.ForeignKey(
                        name: "FK_Refund_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "RefundLine",
                schema: "app",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RefundId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderLineId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    AmountMinor = table.Column<long>(type: "bigint", nullable: false),
                    TaxMinor = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RefundLine", x => new { x.TenantId, x.RefundId, x.OrderLineId });
                    table.CheckConstraint("CK_RefundLine_Amounts", "[TaxMinor] >= 0 AND [AmountMinor] >= [TaxMinor]");
                    table.CheckConstraint("CK_RefundLine_Quantity", "[Quantity] >= 1");
                    table.ForeignKey(
                        name: "FK_RefundLine_OrderLine_TenantId_OrderId_OrderLineId",
                        columns: x => new { x.TenantId, x.OrderId, x.OrderLineId },
                        principalSchema: "app",
                        principalTable: "OrderLine",
                        principalColumns: new[] { "TenantId", "OrderId", "Id" });
                    table.ForeignKey(
                        name: "FK_RefundLine_Refund_TenantId_OrderId_RefundId",
                        columns: x => new { x.TenantId, x.OrderId, x.RefundId },
                        principalSchema: "app",
                        principalTable: "Refund",
                        principalColumns: new[] { "TenantId", "OrderId", "Id" });
                    table.ForeignKey(
                        name: "FK_RefundLine_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenant",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_Customer_TenantId_EmailHash",
                schema: "app",
                table: "Customer",
                columns: new[] { "TenantId", "EmailHash" },
                unique: true,
                filter: "[EmailHash] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryJob_TenantId_OrderId",
                schema: "app",
                table: "DeliveryJob",
                columns: new[] { "TenantId", "OrderId" });

            migrationBuilder.CreateIndex(
                name: "IX_Order_TenantId_CreatedByMembershipId",
                schema: "app",
                table: "Order",
                columns: new[] { "TenantId", "CreatedByMembershipId" });

            migrationBuilder.CreateIndex(
                name: "IX_Order_TenantId_CustomerId",
                schema: "app",
                table: "Order",
                columns: new[] { "TenantId", "CustomerId" });

            migrationBuilder.CreateIndex(
                name: "IX_Order_TenantId_DeviceId",
                schema: "app",
                table: "Order",
                columns: new[] { "TenantId", "DeviceId" });

            migrationBuilder.CreateIndex(
                name: "IX_Order_TenantId_ExternalSource_ExternalId",
                schema: "app",
                table: "Order",
                columns: new[] { "TenantId", "ExternalSource", "ExternalId" },
                unique: true,
                filter: "[ExternalId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Order_TenantId_MenuId",
                schema: "app",
                table: "Order",
                columns: new[] { "TenantId", "MenuId" });

            migrationBuilder.CreateIndex(
                name: "IX_Order_TenantId_StoreId_BusinessDate_Number",
                schema: "app",
                table: "Order",
                columns: new[] { "TenantId", "StoreId", "BusinessDate", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Order_TenantId_StoreId_PickupAtUtc",
                schema: "app",
                table: "Order",
                columns: new[] { "TenantId", "StoreId", "PickupAtUtc" },
                filter: "[PickupAtUtc] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Order_TenantId_StoreId_Status",
                schema: "app",
                table: "Order",
                columns: new[] { "TenantId", "StoreId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Order_TenantId_TrackingTokenHash",
                schema: "app",
                table: "Order",
                columns: new[] { "TenantId", "TrackingTokenHash" },
                unique: true,
                filter: "[TrackingTokenHash] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_OrderDiscount_TenantId_MembershipId",
                schema: "app",
                table: "OrderDiscount",
                columns: new[] { "TenantId", "MembershipId" });

            migrationBuilder.CreateIndex(
                name: "IX_OrderDiscount_TenantId_OrderId",
                schema: "app",
                table: "OrderDiscount",
                columns: new[] { "TenantId", "OrderId" });

            migrationBuilder.CreateIndex(
                name: "IX_OrderLine_TenantId_MenuItemId",
                schema: "app",
                table: "OrderLine",
                columns: new[] { "TenantId", "MenuItemId" });

            migrationBuilder.CreateIndex(
                name: "IX_OrderLine_TenantId_OrderId_ParentLineId",
                schema: "app",
                table: "OrderLine",
                columns: new[] { "TenantId", "OrderId", "ParentLineId" });

            migrationBuilder.CreateIndex(
                name: "IX_OrderLineOption_TenantId_ModifierOptionId",
                schema: "app",
                table: "OrderLineOption",
                columns: new[] { "TenantId", "ModifierOptionId" });

            migrationBuilder.CreateIndex(
                name: "IX_OrderLineOption_TenantId_OrderLineId",
                schema: "app",
                table: "OrderLineOption",
                columns: new[] { "TenantId", "OrderLineId" });

            migrationBuilder.CreateIndex(
                name: "IX_OrderLineTax_TenantId_OrderId_OrderLineId",
                schema: "app",
                table: "OrderLineTax",
                columns: new[] { "TenantId", "OrderId", "OrderLineId" });

            migrationBuilder.CreateIndex(
                name: "IX_OrderLineTax_TenantId_OrderId_OrderTaxId",
                schema: "app",
                table: "OrderLineTax",
                columns: new[] { "TenantId", "OrderId", "OrderTaxId" });

            migrationBuilder.CreateIndex(
                name: "IX_OrderStatusChange_TenantId_OrderId",
                schema: "app",
                table: "OrderStatusChange",
                columns: new[] { "TenantId", "OrderId" });

            migrationBuilder.CreateIndex(
                name: "IX_OrderTax_TenantId_OrderId_Code",
                schema: "app",
                table: "OrderTax",
                columns: new[] { "TenantId", "OrderId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Payment_Provider_ProviderPaymentId",
                schema: "app",
                table: "Payment",
                columns: new[] { "Provider", "ProviderPaymentId" },
                unique: true,
                filter: "[ProviderPaymentId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Refund_TenantId_OrderId_PaymentId",
                schema: "app",
                table: "Refund",
                columns: new[] { "TenantId", "OrderId", "PaymentId" });

            migrationBuilder.CreateIndex(
                name: "IX_Refund_TenantId_PaymentId_ProviderRefundId",
                schema: "app",
                table: "Refund",
                columns: new[] { "TenantId", "PaymentId", "ProviderRefundId" },
                unique: true,
                filter: "[ProviderRefundId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_RefundLine_TenantId_OrderId_OrderLineId",
                schema: "app",
                table: "RefundLine",
                columns: new[] { "TenantId", "OrderId", "OrderLineId" });

            migrationBuilder.CreateIndex(
                name: "IX_RefundLine_TenantId_OrderId_RefundId",
                schema: "app",
                table: "RefundLine",
                columns: new[] { "TenantId", "OrderId", "RefundId" });

            TenantRls.AddTable(migrationBuilder, Schemas.App, "Customer");
            TenantRls.AddTable(migrationBuilder, Schemas.App, "Order");
            TenantRls.AddTable(migrationBuilder, Schemas.App, "OrderLine");
            TenantRls.AddTable(migrationBuilder, Schemas.App, "OrderLineOption");
            TenantRls.AddTable(migrationBuilder, Schemas.App, "OrderTax");
            TenantRls.AddTable(migrationBuilder, Schemas.App, "OrderLineTax");
            TenantRls.AddTable(migrationBuilder, Schemas.App, "OrderDiscount");
            TenantRls.AddTable(migrationBuilder, Schemas.App, "OrderStatusChange");
            TenantRls.AddTable(migrationBuilder, Schemas.App, "DeliveryJob");
            TenantRls.AddTable(migrationBuilder, Schemas.App, "Payment");
            TenantRls.AddTable(migrationBuilder, Schemas.App, "Refund");
            TenantRls.AddTable(migrationBuilder, Schemas.App, "RefundLine");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            TenantRls.RemoveTable(migrationBuilder, Schemas.App, "Customer");
            TenantRls.RemoveTable(migrationBuilder, Schemas.App, "Order");
            TenantRls.RemoveTable(migrationBuilder, Schemas.App, "OrderLine");
            TenantRls.RemoveTable(migrationBuilder, Schemas.App, "OrderLineOption");
            TenantRls.RemoveTable(migrationBuilder, Schemas.App, "OrderTax");
            TenantRls.RemoveTable(migrationBuilder, Schemas.App, "OrderLineTax");
            TenantRls.RemoveTable(migrationBuilder, Schemas.App, "OrderDiscount");
            TenantRls.RemoveTable(migrationBuilder, Schemas.App, "OrderStatusChange");
            TenantRls.RemoveTable(migrationBuilder, Schemas.App, "DeliveryJob");
            TenantRls.RemoveTable(migrationBuilder, Schemas.App, "Payment");
            TenantRls.RemoveTable(migrationBuilder, Schemas.App, "Refund");
            TenantRls.RemoveTable(migrationBuilder, Schemas.App, "RefundLine");

            migrationBuilder.DropTable(
                name: "DeliveryJob",
                schema: "app");

            migrationBuilder.DropTable(
                name: "OrderDiscount",
                schema: "app");

            migrationBuilder.DropTable(
                name: "OrderLineOption",
                schema: "app");

            migrationBuilder.DropTable(
                name: "OrderLineTax",
                schema: "app");

            migrationBuilder.DropTable(
                name: "OrderStatusChange",
                schema: "app");

            migrationBuilder.DropTable(
                name: "RefundLine",
                schema: "app");

            migrationBuilder.DropTable(
                name: "OrderTax",
                schema: "app");

            migrationBuilder.DropTable(
                name: "OrderLine",
                schema: "app");

            migrationBuilder.DropTable(
                name: "Refund",
                schema: "app");

            migrationBuilder.DropTable(
                name: "Payment",
                schema: "app");

            migrationBuilder.DropTable(
                name: "Order",
                schema: "app");

            migrationBuilder.DropTable(
                name: "Customer",
                schema: "app");
        }
    }
}
