using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>
    /// Keeps which part of a line each tax is on, whatever is taken off it, for the reports: a discount holds the tax of that
    /// part only, and refunds that give a line back in parts add up to it.
    /// </summary>
    public partial class TaxableInPart : Migration
    {
        /// <summary>What counts as sold: paid for, and not cancelled since.</summary>
        private const string Counts = "o.[PaymentStatus] <> 'Unpaid' AND o.[Status] NOT IN ('Cancelled', 'Expired')";

        /// <summary>What counts as given back: not refused by the provider, and not money that paid for nothing.</summary>
        private const string CountsAsRefund = "r.[Status] <> 'Failed' AND r.[Reason] <> 'UnusedPayment'";

        private const string IsCharge = "l.[Kind] IN ('DeliveryFee', 'Surcharge')";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "UndiscountedMinor",
                schema: "app",
                table: "OrderLineTax",
                type: "bigint",
                nullable: true);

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
                    SELECT SUM(share.[TaxMinor]) AS [TaxMinor], SUM(tax.[Rate]) AS [Rate], SUM(whole.[TaxableMinor] * tax.[Rate]) AS [RatedMinor]
                    -- Without the hint the server reads the taxes of every restaurant, also for one day of one store.
                    FROM [app].[OrderLineTax] AS share WITH (FORCESEEK)
                    JOIN [app].[OrderTax] AS tax ON tax.[TenantId] = share.[TenantId] AND tax.[Id] = share.[OrderTaxId]
                    -- A choice can be taxed unlike its item, so a tax may apply to a part of the line only. An older order has just
                    -- what the discount left of that part.
                    CROSS APPLY (
                        SELECT COALESCE(
                            share.[UndiscountedMinor],
                            CAST(share.[TaxableMinor] AS decimal(19, 6)) * l.[TotalMinor] / NULLIF(l.[TotalMinor] - l.[DiscountMinor], 0),
                            l.[TotalMinor]) AS [TaxableMinor]
                    ) AS whole
                    WHERE o.[PricesIncludeTax] = 1 AND share.[TenantId] = l.[TenantId] AND share.[OrderLineId] = l.[Id]
                ) AS inside
                CROSS APPLY (SELECT l.[TotalMinor] - l.[DiscountMinor] - ISNULL(inside.[TaxMinor], 0) AS [NetMinor]) AS paid
                CROSS APPLY (
                    SELECT l.[DiscountMinor] - CASE
                        WHEN l.[DiscountMinor] = 0 OR inside.[Rate] IS NULL THEN 0
                        ELSE CAST(ROUND(l.[DiscountMinor] * inside.[RatedMinor] / (l.[TotalMinor] * (1 + inside.[Rate])), 0) AS bigint)
                    END AS [DiscountMinor]
                ) AS given
                WHERE {Counts};
                """);

            migrationBuilder.Sql($"""
                ALTER VIEW [rpt].[TaxEntry] AS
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
                    CAST(ROUND((earlier.[AmountMinor] + given.[AmountMinor]) * CAST(share.[TaxableMinor] AS decimal(19, 6)) / paid.[AmountMinor], 0)
                        - ROUND(earlier.[AmountMinor] * CAST(share.[TaxableMinor] AS decimal(19, 6)) / paid.[AmountMinor], 0) AS bigint)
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
                CROSS APPLY (SELECT NULLIF(l.[TotalMinor] - l.[DiscountMinor], 0) AS [AmountMinor]) AS paid
                CROSS APPLY (SELECT part.[AmountMinor] - IIF(o.[PricesIncludeTax] = 1, 0, part.[TaxMinor]) AS [AmountMinor]) AS given
                -- Rounding the sum so far, not each refund, keeps the cents.
                CROSS APPLY (
                    SELECT ISNULL(SUM(other.[AmountMinor]), 0) - IIF(o.[PricesIncludeTax] = 1, 0, ISNULL(SUM(other.[TaxMinor]), 0)) AS [AmountMinor]
                    FROM [app].[RefundLine] AS other WITH (FORCESEEK)
                    JOIN [app].[Refund] AS sooner WITH (FORCESEEK) ON sooner.[TenantId] = other.[TenantId] AND sooner.[Id] = other.[RefundId]
                    WHERE other.[TenantId] = part.[TenantId] AND other.[OrderId] = r.[OrderId] AND other.[OrderLineId] = part.[OrderLineId]
                        AND (sooner.[CreatedAtUtc] < r.[CreatedAtUtc] OR (sooner.[CreatedAtUtc] = r.[CreatedAtUtc] AND sooner.[Id] < r.[Id]))
                        AND sooner.[Status] <> 'Failed' AND sooner.[Reason] <> 'UnusedPayment'
                ) AS earlier
                WHERE share.[TaxableMinor] > 0 AND {Counts} AND {CountsAsRefund};
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql($"""
                ALTER VIEW [rpt].[TaxEntry] AS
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

            migrationBuilder.DropColumn(
                name: "UndiscountedMinor",
                schema: "app",
                table: "OrderLineTax");
        }
    }
}
