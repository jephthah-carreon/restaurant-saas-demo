# C6 Reporting pipeline

From a paid order to a figure on the dashboard. What counts as a sale is defined once, in the views; everything after that only adds up.

**Decisions:** D12.1, D12.2, D6.3, [ADR-0008](../adr/0008-reporting-in-the-order-database.md)
**Key:** yellow = tables and views · blue = our code · grey = pages

```mermaid
flowchart LR
    classDef db fill:#FFE86D,stroke:#CBB333,color:#574900
    classDef ours fill:#A0C4FB,stroke:#6A8BBF,color:#14315E
    classDef page fill:#DDDDD8,stroke:#A8A8A0,color:#434339
    subgraph orders[What was sold and given back]
        order[(Order, OrderLine, OrderTax<br/>with the store's trading day and hour)]:::db
        refund[(Refund, RefundLine<br/>with the day it was given back)]:::db
        index[(Covering indexes and<br/>a columnstore index)]:::db
    end
    views[/Views rpt.SalesEntry, ProductEntry, TaxEntry<br/>what counts, without the tax inside prices/]:::db
    subgraph worker[Worker]
        repair[Every day<br/>build the last 7 days again]:::ours
        refresh[Every 15 minutes<br/>build the days again on which an order<br/>or refund changed]:::ours
    end
    progress[(SummaryProgress<br/>row version it has reached)]:::db
    summary[(SalesDay, SalesHour,<br/>ProductDay, TaxDay<br/>per store and trading day)]:::db
    subgraph api[API]
        reports[Sales reports<br/>one store at a time]:::ours
        cache[Cache in memory, 30 seconds<br/>asked only for the member's stores]:::ours
    end
    pages[Dashboard and reports<br/>with the time of the last refresh]:::page
    order --> views
    refund --> views
    index -.->|speeds up| views
    views --> repair
    views --> refresh
    repair --> summary
    refresh --> summary
    refresh <--> progress
    views -->|today and yesterday| reports
    summary -->|older days| reports
    progress -->|includes changes up to| reports
    reports --> cache
    cache --> pages
```

## Rules

- **A trading day is always built whole**, in one transaction: its rows go and come back together. Two runs give the same rows, and a reader sees the old day or the new one.
- **Nothing is missed.** The refresh reads row versions up to `MIN_ACTIVE_ROWVERSION()`, and moves its mark only when every day was built.
- **The summaries are checked** by tests, which compare them with the views and the receipts to the cent. The daily job compares nothing: it builds the last 7 days again, so a missed change there is put right.
- **Orders and refunds have their own days.** A refund next week lowers next week's sales and leaves the day of the order alone.
- **A combo is counted as the items in it, or whole.** Each product row also has what it was sold as (`SoldAsId`): the combo it came in, or the item itself. Both ways come to the same net sales.
- **Row-level security** covers the tables, so it covers the views. The summary tables are under the same policy.
- **Refund reasons and discounts by code** are read from the orders for any period, through `rpt.RefundEntry` and `rpt.DiscountEntry`.

## As built at M5

- Views: [`SalesFigures`](../../apps/api/src/Demo.Data/Migrations/20261230010000_SalesFigures.cs) and [`ReportReasons`](../../apps/api/src/Demo.Data/Migrations/20261230040000_ReportReasons.cs). Combos (M7): [`SalesOfCombos`](../../apps/api/src/Demo.Data/Migrations/20261231020000_SalesOfCombos.cs). Refunds of lines taxed in part: [`TaxableInPart`](../../apps/api/src/Demo.Data/Migrations/20270102020000_TaxableInPart.cs). Summaries: [`SalesSummaries`](../../apps/api/src/Demo.Data/Reporting/SalesSummaries.cs). Indexes: [`ReportIndexes`](../../apps/api/src/Demo.Data/Migrations/20261230030000_ReportIndexes.cs).
- Reads: [`SalesReports`](../../apps/api/src/Demo.Features/Reporting/SalesReports.cs) and [`ReportCache`](../../apps/api/src/Demo.Api/Reports/ReportCache.cs).
- How fast each way is with a million orders: [benchmarks](../benchmarks.md) and [report speed](../report-speed.md).

## As built at M8

- The performance page reads one report from the orders, from the orders with the columnstore indexes, and from the summaries, and shows what each took ([`ReportComparisons`](../../apps/api/src/Demo.Features/Performance/ReportComparisons.cs)). It runs in a database of its own ([ADR-0022](../adr/0022-a-database-of-its-own.md)).
- `Reports:ReadLive` makes the dashboard and the reports read every day from the orders. It is there for the [load test](../../load/README.md), and off everywhere else.
- **A migration that changes what a view counts** also sets the mark in `rpt.SummaryProgress` back to zero, as [`RebuildSummaries`](../../apps/api/src/Demo.Data/Migrations/20270102030000_RebuildSummaries.cs) does. Otherwise only days with a changed order, and the last 7, get the new figures.
- A comparison that ended isn't run again for half an hour, also when it stopped because a query took too long.
- The limits on comparisons and on the refunds report are kept in the memory of the API, so they hold for one API process, which is what [ADR-0016](../adr/0016-hosting.md) plans.
