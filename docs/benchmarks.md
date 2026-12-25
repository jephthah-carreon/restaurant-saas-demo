# Benchmarks: a million orders on SQL Server Express

Measured in December 2026, on the small server that production will use as far as a PC can stand in for it. The first part, for issue #349, asked whether the reports still work there. [The second part](#many-visitors-at-once-and-the-performance-page-m8), for issue #398, has ten visitors read them at once, with and without the summary tables.

**In short:** the summary tables answer the sales, product and tax reports in under 0.1 seconds. Refunds by reason and discounts by code have no summary, and take 2 to 4 seconds for a year. Read live, the figures that have one take 1 to 14 seconds for prices without tax and 2 to 36 seconds for prices with tax inside. All ways give the same totals to the cent. The columnstore index, which was meant to speed up the live reads, hardly does on this server.

**With ten visitors at once,** every report is there in a median of 0.05 to 0.11 seconds with the summary tables. Without them 44% of the requests fail, and the dashboard never opens.

## How it was measured

|            |                                                                                                                                                                         |
| ---------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| SQL Server | 2025 Express, 17.0.5065.9 (CU11), in a container on a developer PC                                                                                                      |
| Limits     | 2 CPUs and 2,500 MB for SQL Server, as planned for production ([ADR-0016](adr/0016-hosting.md)). Express itself keeps at most 1,410 MB of data in memory.               |
| Data       | One restaurant per database, made by the generator of #348 with a fixed seed: 3 years, 1,000,000 orders                                                                 |
| Code       | Commit `2a5ee98`                                                                                                                                                        |
| Method     | The median of three runs after one to warm up, one store after the other as the reports do, as the login of the tenant API. No builds or tests ran on the PC meanwhile. |

Both restaurants have about 2,500,000 order lines. The US one has two stores and adds taxes to its prices; its database is 7.1 GB. The Australian one has one store and tax inside its prices; its database is 5.4 GB. Express allows 50 GB. Neither fits in Express's memory, so long live reads also wait for the disk.

A developer PC has faster processors and disks than a rented server. The numbers compare the ways with each other; they don't promise a time in production.

The three ways:

- **Live, rowstore only:** the views over the orders, with the columnstore indexes switched off for the query
- **Live, with columnstore:** the same query, where SQL Server may choose the columnstore indexes
- **Summary tables:** what the reports use for days before yesterday

## Prices without tax (US)

| Query                     | Path                   | Time      | CPU time | Pages read | Time without row-level security |
| ------------------------- | ---------------------- | --------- | -------- | ---------- | ------------------------------- |
| Sales by day, 3 years     | Live, rowstore only    | 13,594 ms | 8,889 ms | 382,737    | 12,560 ms                       |
|                           | Live, with columnstore | 11,928 ms | 6,464 ms | 321,773    | 11,521 ms                       |
|                           | Summary tables         | 68 ms     | 35 ms    | 320        | 67 ms                           |
| Sales by day, 1 year      | Live, rowstore only    | 6,086 ms  | 4,067 ms | 186,338    | 6,054 ms                        |
|                           | Live, with columnstore | 6,155 ms  | 3,246 ms | 171,748    | 6,190 ms                        |
|                           | Summary tables         | 58 ms     | 28 ms    | 113        | 50 ms                           |
| Sales by day, 30 days     | Live, rowstore only    | 986 ms    | 679 ms   | 316,856    | 1,041 ms                        |
|                           | Live, with columnstore | 3,506 ms  | 2,018 ms | 91,674     | 3,455 ms                        |
|                           | Summary tables         | 55 ms     | 25 ms    | 18         | 47 ms                           |
| Products, 1 year          | Live, rowstore only    | 5,525 ms  | 4,586 ms | 205,331    | 4,999 ms                        |
|                           | Live, with columnstore | 4,478 ms  | 2,906 ms | 103,334    | 4,512 ms                        |
|                           | Summary tables         | 54 ms     | 28 ms    | 151        | 50 ms                           |
| Taxes, 1 year             | Live, rowstore only    | 6,893 ms  | 5,989 ms | 534,965    | 6,054 ms                        |
|                           | Live, with columnstore | 7,971 ms  | 6,136 ms | 445,793    | 7,371 ms                        |
|                           | Summary tables         | 55 ms     | 25 ms    | 44         | 46 ms                           |
| Refunds by reason, 1 year | Live                   | 2,800 ms  | 805 ms   | 109,236    | 2,723 ms                        |
| Discounts by code, 1 year | Live                   | 3,169 ms  | 1,972 ms | 71,744     | 3,194 ms                        |

## Prices with tax inside (Australia)

| Query                     | Path                   | Time      | CPU time  | Pages read | Time without row-level security |
| ------------------------- | ---------------------- | --------- | --------- | ---------- | ------------------------------- |
| Sales by day, 3 years     | Live, rowstore only    | 36,213 ms | 21,843 ms | 17,619,370 | 34,327 ms                       |
|                           | Live, with columnstore | 31,259 ms | 18,661 ms | 17,552,654 | 30,451 ms                       |
|                           | Summary tables         | 30 ms     | 15 ms     | 149        | 29 ms                           |
| Sales by day, 1 year      | Live, rowstore only    | 13,413 ms | 8,330 ms  | 6,490,296  | 12,709 ms                       |
|                           | Live, with columnstore | 12,568 ms | 7,146 ms  | 6,470,896  | 12,347 ms                       |
|                           | Summary tables         | 27 ms     | 14 ms     | 53         | 26 ms                           |
| Sales by day, 30 days     | Live, rowstore only    | 1,984 ms  | 1,215 ms  | 668,806    | 2,122 ms                        |
|                           | Live, with columnstore | 2,703 ms  | 1,562 ms  | 662,969    | 2,785 ms                        |
|                           | Summary tables         | 27 ms     | 13 ms     | 9          | 24 ms                           |
| Products, 1 year          | Live, rowstore only    | 11,947 ms | 7,910 ms  | 6,169,088  | 12,263 ms                       |
|                           | Live, with columnstore | 10,317 ms | 6,552 ms  | 6,094,217  | 10,943 ms                       |
|                           | Summary tables         | 28 ms     | 14 ms     | 59         | 25 ms                           |
| Taxes, 1 year             | Live, rowstore only    | 11,822 ms | 6,635 ms  | 5,292,897  | 11,027 ms                       |
|                           | Live, with columnstore | 12,207 ms | 6,178 ms  | 5,191,184  | 10,193 ms                       |
|                           | Summary tables         | 26 ms     | 11 ms     | 9          | 22 ms                           |
| Refunds by reason, 1 year | Live                   | 1,838 ms  | 501 ms    | 93,893     | 1,727 ms                        |
| Discounts by code, 1 year | Live                   | 3,967 ms  | 1,375 ms  | 264,982    | 3,563 ms                        |

## What was found

- **The summaries are what makes the reports fast.** Three years by day take 68 ms instead of 12 to 14 seconds. Their time depends on the number of days, not of orders.
- **The columnstore index gives little here.** Over a year it takes 20 to 37% off the processor time for sales and products in the US, but the time itself stays within a fifth of the time without it. Over 30 days it is slower: 3.5 seconds instead of 1. Express runs columnstore queries on one thread with 352 MB of memory for them, and the views join each order to its lines and taxes.
- **Tax inside prices makes most live reads about twice as slow,** because the tax of each line is looked up. The summaries don't feel it.
- **Row-level security costs little.** With it, live reads take up to 20% longer, and most less than 10%. The differences are close to those between two runs.
- **Refunds and discounts for a year take 2 to 4 seconds.** They are always read from the orders, since no summary keeps reasons and codes. An index on the discounts was left out: that table is 60 MB, and most of the pages are read from the order lines. If a restaurant this size needs a year often, a small summary by code is the better step.
- **Building the summaries** for all three years took 7 minutes (US) and 8 minutes (Australia) with other work running on the PC. That happens once. The daily job for the last 7 days took 18 and 29 seconds.

## Recommendation for the performance page (M8)

Go ahead, with three changes to the plan (D13.1):

1. Make the summary tables the main comparison. Show the columnstore index as measured, also where it is slower, and don't announce it as a big step.
2. Compare a year and three years. Over a few days a live read is fine, which is why the reports read today and yesterday live.
3. Plan 7 to 8 GB of disk for the US restaurant, not the 3 to 4 GB written there. Its tax rows alone take 2.7 GB.

The live query over three years takes up to 36 seconds, 22 of them processor time. On a public page it needs the limits that D13.1 plans: a role of its own, one run at a time and a stored result.

The columnstore indexes stay until M8 has measured them on the real server. If they give no more there, dropping them saves space and work on every order.

## Many visitors at once, and the performance page (M8)

Measured on 26 December 2026 on the US restaurant, made again with 1,000,000 orders and 2,497,746 lines after combos were added (M7).

|          |                                                                                                                                                                                                                |
| -------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Hardware | A laptop with an Intel Core Ultra 5 225U and 16 GB of memory, which ran the test, the API and SQL Server. SQL Server 2025 Express in a container with 2 CPUs and 2,500 MB.                                     |
| Code     | Commit `6d0d74f`                                                                                                                                                                                               |
| Load     | [`load/reports.js`](../load/reports.js) with k6: ten visitors for 3 minutes. Each opens the dashboard, sales by day, products and taxes for 30 to 365 days of their own, and looks at each for 1 to 3 seconds. |
| The two  | As it is, with the summary tables; and with `Reports:ReadLive`, where the same endpoints read every day from the orders                                                                                        |

### Ten visitors at once

| Report       | Summary tables, median | 95% within | Failed | Read live, median | 95% within | Failed   |
| ------------ | ---------------------- | ---------- | ------ | ----------------- | ---------- | -------- |
| Dashboard    | 112 ms                 | 253 ms     | 0%     | none answered     |            | 16 of 16 |
| Sales by day | 64 ms                  | 91 ms      | 0%     | 20.2 s            | 43.4 s     | 1 of 16  |
| Products     | 62 ms                  | 87 ms      | 0%     | 14.6 s            | 33.2 s     | 2 of 15  |
| Taxes        | 47 ms                  | 67 ms      | 0%     | 51.8 s            | 53.9 s     | 6 of 10  |

The times are of the requests that were answered. The others ran into the API's limit of 30 seconds for a query, or k6's of 60 seconds for an answer. In the same 3 minutes the ten visitors got 876 reports with the summaries and 32 without.

One visitor alone waits a median of 14.6 seconds for the dashboard without the summaries, 3.6 for sales by day, 3.3 for products and 7.8 for taxes, and nothing fails. Those are six visits, so take them as a rough size. So the live reads don't only take long, they also get in each other's way: two processors are busy with a single one.

### The three ways again, on the performance page

The page's own measurements: the median of three runs after one to warm up, both stores, at most two processors for a query.

| Report                | Way                      | Time      | Pages read | Against the orders |
| --------------------- | ------------------------ | --------- | ---------- | ------------------ |
| Sales by day, 3 years | Orders                   | 12,684 ms | 333,761    |                    |
|                       | Orders, with columnstore | 11,121 ms | 267,575    | 1.1 times faster   |
|                       | Summary tables           | 61 ms     | 319        | 210 times faster   |
| Sales by day, 1 year  | Orders                   | 5,962 ms  | 186,338    |                    |
|                       | Orders, with columnstore | 4,286 ms  | 120,191    | 1.4 times faster   |
|                       | Summary tables           | 17 ms     | 112        | 350 times faster   |
| Products, 1 year      | Orders                   | 7,599 ms  | 166,150    |                    |
|                       | Orders, with columnstore | 2,517 ms  | 51,648     | 3 times faster     |
|                       | Summary tables           | 16 ms     | 172        | 480 times faster   |
| Taxes, 1 year         | Orders                   | 12,772 ms | 384,266    |                    |
|                       | Orders, with columnstore | 12,160 ms | 333,634    | About the same     |
|                       | Summary tables           | 9 ms      | 43         | 1,400 times faster |

All ways gave the same rows to the cent. Other work ran on the PC during the first one, taxes, so it may look slower than it is. The columnstore index does better here than in the first part, above all for products. The summaries are still what makes the difference.

### What the other restaurants notice

One person at Harbor Grill, asking again and again for 45 seconds while a comparison of taxes ran for Big Data Bistro:

| Request          | Alone, median | 95% within | During a comparison, median | 95% within |
| ---------------- | ------------- | ---------- | --------------------------- | ---------- |
| Storefront menu  | 63 ms         | 83 ms      | 60 ms                       | 157 ms     |
| Back office menu | 43 ms         | 59 ms      | 42 ms                       | 102 ms     |
| Refunds report   | 17 ms         | 27 ms      | 16 ms                       | 84 ms      |

So most requests are as fast as ever, and the slowest take two to three times as long.

### What only the real server can show (M6)

- The same comparisons on the performance page, once it is live. A rented server has slower processors and disks than this laptop.
- Whether the columnstore indexes are worth their space there. If they aren't, they go, and ADR-0008 gets a successor or a note.
- Whether a comparison slows the other restaurants down more than here. Load tests never run against the live demo, so that is watched in the server's own numbers.
