# ADR-0008: Reports from the order database: views, a columnstore index and summary tables

- **Status:** Accepted
- **Date:** 2026-12-25
- **References:** D3.3, D6.3, D12.1, D12.2, D13.1, R1

## Context

A restaurant's dashboard and reports add up sales, products, taxes and refunds, for today and for years back. The figures have to agree with the receipts to the cent, and today's have to follow a sale at once. The large demo restaurant has about 1,000,000 orders and 2,500,000 lines. Production is one small server with SQL Server Express: 2 CPUs and 2,500 MB for the database, a 1,410 MB buffer pool, and columnstore queries on one thread ([ADR-0016](0016-hosting.md)).

Reports read many rows of the tables that checkout writes, and every row is under row-level security ([ADR-0004](0004-tenancy-and-row-level-security.md)).

## Decision

**Reports stay in the order database, in three layers that share one definition of a sale.**

1. **Views say what counts.** `rpt.SalesEntry`, `ProductEntry` and `TaxEntry` turn paid orders and refunds into amounts without the tax inside a price. Sales, products and taxes come from them, directly or through a summary; refund reasons and discount codes have two views of their own that count the same orders. A refund counts on the day it was given back.
2. **The trading day is stored.** Each order gets its `BusinessDate` and local hour when it is placed, from the store's time zone and closing hour, and they never change. No report works out a time zone.
3. **Today and yesterday are read live,** over covering indexes and a nonclustered columnstore index on orders and lines.
4. **Older days come from summary tables** per store and trading day: by source and type, by hour, by product and by tax.
   - A job in the worker ([ADR-0020](0020-jobs-in-a-worker.md)) runs every 15 minutes. It finds the store days on which an order or refund changed and builds each of them again as a whole, in one transaction. Building a day twice changes nothing.
   - It looks for changes by `rowversion`, up to `MIN_ACTIVE_ROWVERSION()`. A change that is still being saved can carry a lower version than one already read, and would be missed for good otherwise.
   - A second job builds the last 7 days again every day.
5. **Answers are cached for 30 seconds** in the API's memory, with the restaurant, stores and period in the key. A page with older days says up to when it includes changes.

Tests compare the summaries with the live views and the receipts, to the cent.

## Options considered

Measured with a million orders on Express, with the limits of the planned server ([benchmarks](../benchmarks.md)):

| Sales by day      | Live, rowstore only | Live, with columnstore | Summary tables |
| ----------------- | ------------------- | ---------------------- | -------------- |
| US, 30 days       | 1.0 s               | 3.5 s                  | 0.06 s         |
| US, 1 year        | 6.1 s               | 6.2 s                  | 0.06 s         |
| US, 3 years       | 13.6 s              | 11.9 s                 | 0.07 s         |
| Australia, 1 year | 13.4 s              | 12.6 s                 | 0.03 s         |

All three gave the same totals to the cent. Row-level security added less than 10% to the live reads, and at most 8 ms to the summaries.

- **Summary tables with live reads for today (chosen).** The time of a query depends on the number of days, not of orders.
- **Live queries only, with the columnstore index.** Nothing to refresh and always up to date. It reads every order of the period, so a long period gets slower as a restaurant grows. It stays as the way to read recent days and to check the summaries.
- **Indexed views.** SQL Server would keep the totals itself, but not on tables under row-level security, and each checkout would wait for the same daily row.
- **Counters updated by checkout.** Always up to date, but each refund and correction has to reach every counter, and a mistake stays until someone builds the totals again.
- **A copy of the database for reading, a warehouse or an analytics engine.** They keep reports away from checkout. Each adds a server, a feed and a cost that a restaurant's data doesn't call for.

## Trade-offs

- Older days can be up to 15 minutes behind after a late refund. The page says so.
- The same amounts are stored twice. The tests are there to find a difference, and the daily job puts one right in the last 7 days.
- The indexes take space and a little time on each order. The columnstore index hardly speeds up anything on this server, and it is slower over a few days. It stays until the performance page has measured the real server, and is the first thing to drop if it gives no more there.
- Refunds by reason and discounts by code are read live for any period, since no summary keeps them. A year takes 2 to 4 seconds with a million orders.
- Express has no online index builds, so a new index on a filled orders table stops checkout while it is built.

## Consequences

- A new figure starts in a view. If it has to be fast over years, it gets a column in a summary, and the summaries are built again.
- Changing a store's time zone or closing hour works from the next trading day. Past days stay as they were.
- Reports and checkout share one server. Revisit with a readable copy or a separate reporting database if reports slow checkout down, or if a restaurant's database outgrows Express.
