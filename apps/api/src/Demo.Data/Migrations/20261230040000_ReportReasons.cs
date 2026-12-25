using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Demo.Data.Migrations
{
    /// <summary>Why money went back and what discounts were, for the report on both (D10.4 (5)).</summary>
    public partial class ReportReasons : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Both count what rpt.SalesEntry counts. The note of a refund and what staff wrote for a discount stay out: they
            // can name the customer.
            migrationBuilder.Sql("""
                CREATE VIEW [rpt].[RefundEntry] AS
                SELECT r.[TenantId], o.[StoreId], r.[BusinessDate], r.[Reason], o.[Currency],
                    back.[ItemsMinor], back.[FeesMinor], r.[TaxMinor], r.[TipMinor]
                FROM [app].[Refund] AS r
                JOIN [app].[Order] AS o ON o.[TenantId] = r.[TenantId] AND o.[Id] = r.[OrderId]
                CROSS APPLY (
                    SELECT ISNULL(SUM(IIF(l.[Kind] IN ('DeliveryFee', 'Surcharge'), 0, part.[AmountMinor] - part.[TaxMinor])), 0) AS [ItemsMinor],
                        ISNULL(SUM(IIF(l.[Kind] IN ('DeliveryFee', 'Surcharge'), part.[AmountMinor] - part.[TaxMinor], 0)), 0) AS [FeesMinor]
                    FROM [app].[RefundLine] AS part
                    JOIN [app].[OrderLine] AS l ON l.[TenantId] = part.[TenantId] AND l.[Id] = part.[OrderLineId]
                    WHERE part.[TenantId] = r.[TenantId] AND part.[RefundId] = r.[Id]
                ) AS back
                WHERE o.[PaymentStatus] <> 'Unpaid' AND o.[Status] NOT IN ('Cancelled', 'Expired')
                    AND r.[Status] <> 'Failed' AND r.[Reason] <> 'UnusedPayment';
                """);

            // Without tax an order's discounts come to an amount of its own, which they share by what each took off. Rounding
            // the sum so far, not each part, keeps the cents. The store and the day follow from the order; naming them lets the
            // server read only the days asked for.
            migrationBuilder.Sql("""
                CREATE VIEW [rpt].[DiscountEntry] AS
                SELECT part.[TenantId], part.[StoreId], part.[BusinessDate], part.[Kind], part.[Code], part.[Currency],
                    CAST(ROUND(part.[NetMinor] * part.[UpTo] / part.[Every], 0) - ROUND(part.[NetMinor] * part.[Before] / part.[Every], 0) AS bigint) AS [AmountMinor]
                FROM (
                    SELECT given.[TenantId], sold.[StoreId], sold.[BusinessDate], given.[Kind], given.[Code], sold.[Currency],
                        CAST(sold.[DiscountMinor] AS decimal(19, 4)) AS [NetMinor],
                        SUM(given.[AmountMinor]) OVER (PARTITION BY given.[TenantId], sold.[StoreId], sold.[BusinessDate], given.[OrderId]) AS [Every],
                        SUM(given.[AmountMinor]) OVER (PARTITION BY given.[TenantId], sold.[StoreId], sold.[BusinessDate], given.[OrderId] ORDER BY given.[Id] ROWS UNBOUNDED PRECEDING) AS [UpTo],
                        SUM(given.[AmountMinor]) OVER (PARTITION BY given.[TenantId], sold.[StoreId], sold.[BusinessDate], given.[OrderId] ORDER BY given.[Id] ROWS UNBOUNDED PRECEDING) - given.[AmountMinor] AS [Before]
                    FROM [app].[OrderDiscount] AS given
                    JOIN (
                        SELECT l.[TenantId], l.[OrderId], l.[StoreId], l.[BusinessDate], l.[Currency], SUM(l.[DiscountMinor]) AS [DiscountMinor]
                        FROM [rpt].[SoldLine] AS l
                        WHERE l.[IsCharge] = 0 AND EXISTS (
                            SELECT 1 FROM [app].[OrderDiscount] AS d WHERE d.[TenantId] = l.[TenantId] AND d.[OrderId] = l.[OrderId] AND d.[AmountMinor] > 0)
                        GROUP BY l.[TenantId], l.[OrderId], l.[StoreId], l.[BusinessDate], l.[Currency]
                    ) AS sold ON sold.[TenantId] = given.[TenantId] AND sold.[OrderId] = given.[OrderId]
                    WHERE given.[AmountMinor] > 0
                ) AS part;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW [rpt].[DiscountEntry];");
            migrationBuilder.Sql("DROP VIEW [rpt].[RefundEntry];");
        }
    }
}
