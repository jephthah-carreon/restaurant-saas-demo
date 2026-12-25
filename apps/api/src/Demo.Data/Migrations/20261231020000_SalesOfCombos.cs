using System;
using Demo.Data.Migrating;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>The combo an item was sold in, so the reports can count combos whole (D12.2 (6)).</summary>
    public partial class SalesOfCombos : Migration
    {
        /// <summary>What counts as sold: paid for, and not cancelled since.</summary>
        private const string Counts = "o.[PaymentStatus] <> 'Unpaid' AND o.[Status] NOT IN ('Cancelled', 'Expired')";

        /// <summary>What counts as given back: not refused by the provider, and not money that paid for nothing.</summary>
        private const string CountsAsRefund = "r.[Status] <> 'Failed' AND r.[Reason] <> 'UnusedPayment'";

        private const string IsCharge = "l.[Kind] IN ('DeliveryFee', 'Surcharge')";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Without the policy every restaurant's rows are seen, whoever runs this.
            TenantRls.RemoveTable(migrationBuilder, Schemas.Reporting, "ProductDay");

            migrationBuilder.DropPrimaryKey(
                name: "PK_ProductDay",
                schema: "rpt",
                table: "ProductDay");

            migrationBuilder.AddColumn<Guid>(
                name: "SoldAsId",
                schema: "rpt",
                table: "ProductDay",
                type: "uniqueidentifier",
                nullable: true);

            // Nothing was sold in a combo before.
            migrationBuilder.Sql("UPDATE [rpt].[ProductDay] SET [SoldAsId] = [MenuItemId];");

            // Without a default, a worker of the version before can't add a row that lacks it.
            migrationBuilder.AlterColumn<Guid>(
                name: "SoldAsId",
                schema: "rpt",
                table: "ProductDay",
                type: "uniqueidentifier",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.AddPrimaryKey(
                name: "PK_ProductDay",
                schema: "rpt",
                table: "ProductDay",
                columns: new[] { "TenantId", "StoreId", "BusinessDate", "MenuItemId", "SoldAsId", "Currency" });

            TenantRls.AddTable(migrationBuilder, Schemas.Reporting, "ProductDay");

            migrationBuilder.Sql($"""
                ALTER VIEW [rpt].[SoldLine] AS
                SELECT o.[TenantId], o.[StoreId], o.[BusinessDate], o.[LocalHour], o.[Source], o.[Type], o.[Currency], o.[TaxMinor], o.[TipMinor],
                    l.[OrderId], l.[Id] AS [OrderLineId], l.[ParentLineId], l.[MenuItemId], l.[Quantity],
                    CAST(IIF({IsCharge}, 1, 0) AS bit) AS [IsCharge],
                    paid.[NetMinor] + given.[DiscountMinor] AS [GrossMinor],
                    given.[DiscountMinor],
                    paid.[NetMinor]
                FROM [app].[Order] AS o
                JOIN [app].[OrderLine] AS l ON l.[TenantId] = o.[TenantId] AND l.[OrderId] = o.[Id]
                OUTER APPLY (
                    SELECT SUM(share.[TaxMinor]) AS [TaxMinor], SUM(tax.[Rate]) AS [Rate], SUM(share.[TaxableMinor] * tax.[Rate]) AS [RatedMinor]
                    -- Without the hint the server reads the taxes of every restaurant, also for one day of one store.
                    FROM [app].[OrderLineTax] AS share WITH (FORCESEEK)
                    JOIN [app].[OrderTax] AS tax ON tax.[TenantId] = share.[TenantId] AND tax.[Id] = share.[OrderTaxId]
                    WHERE o.[PricesIncludeTax] = 1 AND share.[TenantId] = l.[TenantId] AND share.[OrderLineId] = l.[Id]
                ) AS inside
                CROSS APPLY (SELECT l.[TotalMinor] - l.[DiscountMinor] - ISNULL(inside.[TaxMinor], 0) AS [NetMinor]) AS paid
                CROSS APPLY (
                    SELECT l.[DiscountMinor] - CASE
                        WHEN l.[DiscountMinor] = 0 OR inside.[Rate] IS NULL THEN 0
                        -- A choice can be taxed unlike its item, so a tax may apply to a part of the line only.
                        WHEN l.[TotalMinor] > l.[DiscountMinor] THEN CAST(ROUND(
                            l.[DiscountMinor] * inside.[RatedMinor] / ((l.[TotalMinor] - l.[DiscountMinor]) * (1 + inside.[Rate])), 0) AS bigint)
                        ELSE CAST(ROUND(l.[DiscountMinor] * inside.[Rate] / (1 + inside.[Rate]), 0) AS bigint)
                    END AS [DiscountMinor]
                ) AS given
                WHERE {Counts};
                """);

            migrationBuilder.Sql($"""
                ALTER VIEW [rpt].[ProductEntry] AS
                SELECT l.[TenantId], l.[StoreId], l.[BusinessDate], l.[OrderId], l.[MenuItemId], ISNULL(combo.[MenuItemId], l.[MenuItemId]) AS [SoldAsId], l.[Currency],
                    l.[Quantity], 0 AS [RefundedQuantity], l.[GrossMinor], l.[DiscountMinor], CAST(0 AS bigint) AS [RefundMinor]
                FROM [rpt].[SoldLine] AS l
                LEFT JOIN [app].[OrderLine] AS combo WITH (FORCESEEK) ON combo.[TenantId] = l.[TenantId] AND combo.[Id] = l.[ParentLineId]
                WHERE l.[MenuItemId] IS NOT NULL
                UNION ALL
                SELECT r.[TenantId], o.[StoreId], r.[BusinessDate], r.[OrderId], l.[MenuItemId], ISNULL(combo.[MenuItemId], l.[MenuItemId]), o.[Currency],
                    0, part.[Quantity], 0, 0, part.[AmountMinor] - part.[TaxMinor]
                FROM [app].[Refund] AS r
                JOIN [app].[Order] AS o ON o.[TenantId] = r.[TenantId] AND o.[Id] = r.[OrderId]
                JOIN [app].[RefundLine] AS part ON part.[TenantId] = r.[TenantId] AND part.[RefundId] = r.[Id]
                JOIN [app].[OrderLine] AS l ON l.[TenantId] = part.[TenantId] AND l.[Id] = part.[OrderLineId]
                LEFT JOIN [app].[OrderLine] AS combo WITH (FORCESEEK) ON combo.[TenantId] = l.[TenantId] AND combo.[Id] = l.[ParentLineId]
                WHERE l.[MenuItemId] IS NOT NULL AND {Counts} AND {CountsAsRefund};
                """);

            // The products need the combo a line came in; without its column here they read every line of the restaurant instead.
            migrationBuilder.DropIndex(name: "NCCI_OrderLine", schema: "app", table: "OrderLine");
            migrationBuilder.CreateColumnstoreIndex(
                "NCCI_OrderLine", "app", "OrderLine", ["TenantId", "OrderId", "Id", "ParentLineId", "Kind", "MenuItemId", "Quantity", "TotalMinor", "DiscountMinor"]);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql($"""
                ALTER VIEW [rpt].[ProductEntry] AS
                SELECT l.[TenantId], l.[StoreId], l.[BusinessDate], l.[OrderId], l.[MenuItemId], l.[Currency],
                    l.[Quantity], 0 AS [RefundedQuantity], l.[GrossMinor], l.[DiscountMinor], CAST(0 AS bigint) AS [RefundMinor]
                FROM [rpt].[SoldLine] AS l
                WHERE l.[MenuItemId] IS NOT NULL
                UNION ALL
                SELECT r.[TenantId], o.[StoreId], r.[BusinessDate], r.[OrderId], l.[MenuItemId], o.[Currency],
                    0, part.[Quantity], 0, 0, part.[AmountMinor] - part.[TaxMinor]
                FROM [app].[Refund] AS r
                JOIN [app].[Order] AS o ON o.[TenantId] = r.[TenantId] AND o.[Id] = r.[OrderId]
                JOIN [app].[RefundLine] AS part ON part.[TenantId] = r.[TenantId] AND part.[RefundId] = r.[Id]
                JOIN [app].[OrderLine] AS l ON l.[TenantId] = part.[TenantId] AND l.[Id] = part.[OrderLineId]
                WHERE l.[MenuItemId] IS NOT NULL AND {Counts} AND {CountsAsRefund};
                """);

            migrationBuilder.Sql($"""
                ALTER VIEW [rpt].[SoldLine] AS
                SELECT o.[TenantId], o.[StoreId], o.[BusinessDate], o.[LocalHour], o.[Source], o.[Type], o.[Currency], o.[TaxMinor], o.[TipMinor],
                    l.[OrderId], l.[Id] AS [OrderLineId], l.[MenuItemId], l.[Quantity],
                    CAST(IIF({IsCharge}, 1, 0) AS bit) AS [IsCharge],
                    paid.[NetMinor] + given.[DiscountMinor] AS [GrossMinor],
                    given.[DiscountMinor],
                    paid.[NetMinor]
                FROM [app].[Order] AS o
                JOIN [app].[OrderLine] AS l ON l.[TenantId] = o.[TenantId] AND l.[OrderId] = o.[Id]
                OUTER APPLY (
                    SELECT SUM(share.[TaxMinor]) AS [TaxMinor], SUM(tax.[Rate]) AS [Rate], SUM(share.[TaxableMinor] * tax.[Rate]) AS [RatedMinor]
                    -- Without the hint the server reads the taxes of every restaurant, also for one day of one store.
                    FROM [app].[OrderLineTax] AS share WITH (FORCESEEK)
                    JOIN [app].[OrderTax] AS tax ON tax.[TenantId] = share.[TenantId] AND tax.[Id] = share.[OrderTaxId]
                    WHERE o.[PricesIncludeTax] = 1 AND share.[TenantId] = l.[TenantId] AND share.[OrderLineId] = l.[Id]
                ) AS inside
                CROSS APPLY (SELECT l.[TotalMinor] - l.[DiscountMinor] - ISNULL(inside.[TaxMinor], 0) AS [NetMinor]) AS paid
                CROSS APPLY (
                    SELECT l.[DiscountMinor] - CASE
                        WHEN l.[DiscountMinor] = 0 OR inside.[Rate] IS NULL THEN 0
                        -- A choice can be taxed unlike its item, so a tax may apply to a part of the line only.
                        WHEN l.[TotalMinor] > l.[DiscountMinor] THEN CAST(ROUND(
                            l.[DiscountMinor] * inside.[RatedMinor] / ((l.[TotalMinor] - l.[DiscountMinor]) * (1 + inside.[Rate])), 0) AS bigint)
                        ELSE CAST(ROUND(l.[DiscountMinor] * inside.[Rate] / (1 + inside.[Rate]), 0) AS bigint)
                    END AS [DiscountMinor]
                ) AS given
                WHERE {Counts};
                """);

            // Without the policy every restaurant's rows are seen, whoever runs this.
            TenantRls.RemoveTable(migrationBuilder, Schemas.Reporting, "ProductDay");

            migrationBuilder.DropPrimaryKey(
                name: "PK_ProductDay",
                schema: "rpt",
                table: "ProductDay");

            migrationBuilder.DropColumn(
                name: "SoldAsId",
                schema: "rpt",
                table: "ProductDay");

            // An item sold alone and in a combo has one row again.
            migrationBuilder.Sql("""
                SELECT [TenantId], [StoreId], [BusinessDate], [MenuItemId], [Currency], SUM([Quantity]) AS [Quantity], SUM([RefundedQuantity]) AS [RefundedQuantity],
                    SUM([GrossMinor]) AS [GrossMinor], SUM([DiscountMinor]) AS [DiscountMinor], SUM([RefundMinor]) AS [RefundMinor]
                INTO #Merged
                FROM [rpt].[ProductDay]
                GROUP BY [TenantId], [StoreId], [BusinessDate], [MenuItemId], [Currency];
                DELETE FROM [rpt].[ProductDay];
                INSERT INTO [rpt].[ProductDay] ([TenantId], [StoreId], [BusinessDate], [MenuItemId], [Currency],
                    [Quantity], [RefundedQuantity], [GrossMinor], [DiscountMinor], [RefundMinor])
                SELECT [TenantId], [StoreId], [BusinessDate], [MenuItemId], [Currency],
                    [Quantity], [RefundedQuantity], [GrossMinor], [DiscountMinor], [RefundMinor]
                FROM #Merged;
                DROP TABLE #Merged;
                """);

            migrationBuilder.AddPrimaryKey(
                name: "PK_ProductDay",
                schema: "rpt",
                table: "ProductDay",
                columns: new[] { "TenantId", "StoreId", "BusinessDate", "MenuItemId", "Currency" });

            TenantRls.AddTable(migrationBuilder, Schemas.Reporting, "ProductDay");

            migrationBuilder.DropIndex(name: "NCCI_OrderLine", schema: "app", table: "OrderLine");
            migrationBuilder.CreateColumnstoreIndex(
                "NCCI_OrderLine", "app", "OrderLine", ["TenantId", "OrderId", "Id", "Kind", "MenuItemId", "Quantity", "TotalMinor", "DiscountMinor"]);
        }
    }
}
