using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>The figures of the reports, worked out from the orders (D12.2 (1)), and the hour a refund was given back.</summary>
    public partial class SalesFigures : Migration
    {
        /// <summary>What counts as sold: paid for, and not cancelled since.</summary>
        private const string Counts = "o.[PaymentStatus] <> 'Unpaid' AND o.[Status] NOT IN ('Cancelled', 'Expired')";

        /// <summary>What counts as given back: not refused by the provider, and not money that paid for nothing.</summary>
        private const string CountsAsRefund = "r.[Status] <> 'Failed' AND r.[Reason] <> 'UnusedPayment'";

        private const string IsCharge = "l.[Kind] IN ('DeliveryFee', 'Surcharge')";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "LocalHour",
                schema: "app",
                table: "Refund",
                type: "int",
                nullable: true);

            // No hour was kept for earlier refunds, so each gets the hour of its order.
            migrationBuilder.Sql("""
                UPDATE r
                SET [LocalHour] = o.[LocalHour]
                FROM [app].[Refund] AS r
                JOIN [app].[Order] AS o ON o.[TenantId] = r.[TenantId] AND o.[Id] = r.[OrderId];
                """);

            migrationBuilder.AlterColumn<int>(
                name: "LocalHour",
                schema: "app",
                table: "Refund",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Refund_LocalHour",
                schema: "app",
                table: "Refund",
                sql: "[LocalHour] BETWEEN 0 AND 23");

            // Prices with tax inside lose it here, so no other view has to know. The line's own tax share is exact. A discount
            // has no share of its own, so its tax is worked out from the rates, and gross follows from the other two.
            migrationBuilder.Sql($"""
                CREATE VIEW [rpt].[SoldLine] AS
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

            migrationBuilder.Sql($"""
                CREATE VIEW [rpt].[SalesEntry] AS
                SELECT l.[TenantId], l.[StoreId], l.[BusinessDate], l.[LocalHour], l.[OrderId], l.[Source], l.[Type], l.[Currency],
                    1 AS [Orders], 0 AS [Refunds],
                    SUM(IIF(l.[IsCharge] = 0, l.[GrossMinor], 0)) AS [GrossMinor],
                    SUM(IIF(l.[IsCharge] = 0, l.[DiscountMinor], 0)) AS [DiscountMinor], CAST(0 AS bigint) AS [RefundMinor],
                    l.[TaxMinor], CAST(0 AS bigint) AS [TaxRefundMinor],
                    l.[TipMinor], CAST(0 AS bigint) AS [TipRefundMinor],
                    SUM(IIF(l.[IsCharge] = 1, l.[NetMinor], 0)) AS [FeeMinor], CAST(0 AS bigint) AS [FeeRefundMinor]
                FROM [rpt].[SoldLine] AS l
                GROUP BY l.[TenantId], l.[StoreId], l.[BusinessDate], l.[LocalHour], l.[OrderId], l.[Source], l.[Type], l.[Currency], l.[TaxMinor], l.[TipMinor]
                UNION ALL
                SELECT r.[TenantId], o.[StoreId], r.[BusinessDate], r.[LocalHour], r.[OrderId], o.[Source], o.[Type], o.[Currency],
                    0, 1,
                    0, 0, back.[RefundMinor],
                    0, r.[TaxMinor],
                    0, r.[TipMinor],
                    0, back.[FeeRefundMinor]
                FROM [app].[Refund] AS r
                JOIN [app].[Order] AS o ON o.[TenantId] = r.[TenantId] AND o.[Id] = r.[OrderId]
                CROSS APPLY (
                    SELECT ISNULL(SUM(IIF({IsCharge}, 0, part.[AmountMinor] - part.[TaxMinor])), 0) AS [RefundMinor],
                        ISNULL(SUM(IIF({IsCharge}, part.[AmountMinor] - part.[TaxMinor], 0)), 0) AS [FeeRefundMinor]
                    FROM [app].[RefundLine] AS part
                    JOIN [app].[OrderLine] AS l ON l.[TenantId] = part.[TenantId] AND l.[Id] = part.[OrderLineId]
                    WHERE part.[TenantId] = r.[TenantId] AND part.[RefundId] = r.[Id]
                ) AS back
                WHERE {Counts} AND {CountsAsRefund};
                """);

            migrationBuilder.Sql($"""
                CREATE VIEW [rpt].[ProductEntry] AS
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

            // A tax is on the line without any of the taxes inside it. Of a refund it is on the same part as of the line, and
            // taxes inside the prices are inside that part.
            migrationBuilder.Sql($"""
                CREATE VIEW [rpt].[TaxEntry] AS
                SELECT o.[TenantId], o.[StoreId], o.[BusinessDate], tax.[OrderId], tax.[Code], tax.[Name], tax.[Rate], o.[Currency],
                    tax.[TaxableMinor] - ISNULL(inside.[TaxMinor], 0) AS [TaxableMinor], tax.[TaxMinor],
                    CAST(0 AS bigint) AS [TaxableRefundMinor], CAST(0 AS bigint) AS [TaxRefundMinor]
                FROM [app].[Order] AS o
                JOIN [app].[OrderTax] AS tax ON tax.[TenantId] = o.[TenantId] AND tax.[OrderId] = o.[Id]
                OUTER APPLY (
                    SELECT SUM(every.[TaxMinor]) AS [TaxMinor]
                    FROM [app].[OrderLineTax] AS share WITH (FORCESEEK)
                    JOIN [app].[OrderLineTax] AS every WITH (FORCESEEK) ON every.[TenantId] = share.[TenantId] AND every.[OrderLineId] = share.[OrderLineId]
                    WHERE o.[PricesIncludeTax] = 1 AND share.[TenantId] = tax.[TenantId] AND share.[OrderId] = tax.[OrderId] AND share.[OrderTaxId] = tax.[Id]
                ) AS inside
                WHERE tax.[TaxableMinor] > 0 AND {Counts}
                UNION ALL
                SELECT r.[TenantId], o.[StoreId], r.[BusinessDate], r.[OrderId], tax.[Code], tax.[Name], tax.[Rate], o.[Currency],
                    0, 0,
                    CAST(ROUND(
                        (part.[AmountMinor] - IIF(o.[PricesIncludeTax] = 1, 0, part.[TaxMinor])) * CAST(share.[TaxableMinor] AS decimal(19, 6))
                            / NULLIF(l.[TotalMinor] - l.[DiscountMinor], 0), 0) AS bigint)
                        - IIF(o.[PricesIncludeTax] = 1, part.[TaxMinor], 0),
                    ISNULL(back.[TaxMinor], 0)
                FROM [app].[Refund] AS r
                JOIN [app].[Order] AS o ON o.[TenantId] = r.[TenantId] AND o.[Id] = r.[OrderId]
                JOIN [app].[RefundLine] AS part ON part.[TenantId] = r.[TenantId] AND part.[RefundId] = r.[Id]
                JOIN [app].[OrderLine] AS l ON l.[TenantId] = part.[TenantId] AND l.[Id] = part.[OrderLineId]
                JOIN [app].[OrderLineTax] AS share ON share.[TenantId] = part.[TenantId] AND share.[OrderLineId] = part.[OrderLineId]
                JOIN [app].[OrderTax] AS tax ON tax.[TenantId] = share.[TenantId] AND tax.[Id] = share.[OrderTaxId]
                LEFT JOIN [app].[RefundLineTax] AS back ON back.[TenantId] = part.[TenantId] AND back.[RefundId] = part.[RefundId]
                    AND back.[OrderLineId] = part.[OrderLineId] AND back.[OrderTaxId] = share.[OrderTaxId]
                WHERE share.[TaxableMinor] > 0 AND {Counts} AND {CountsAsRefund};
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var view in (string[])["TaxEntry", "ProductEntry", "SalesEntry", "SoldLine"])
            {
                migrationBuilder.Sql($"DROP VIEW [rpt].[{view}];");
            }

            migrationBuilder.DropCheckConstraint(
                name: "CK_Refund_LocalHour",
                schema: "app",
                table: "Refund");

            migrationBuilder.DropColumn(
                name: "LocalHour",
                schema: "app",
                table: "Refund");
        }
    }
}
