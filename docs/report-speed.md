# Speed of the report queries

Measured on 25 December 2026 for issue #336, on SQL Server 2025 Express in a container with 4 GB of memory on a developer PC. One restaurant with 2 stores and taxes on top of its prices had 1,000,000 orders and 2,500,000 lines over 3 years. Each time is the median of three runs with the data in memory; it says how the variants compare, not how fast a server is.

| Query                 | Before    | Covering indexes | With columnstore | The same without row-level security |
| --------------------- | --------- | ---------------- | ---------------- | ----------------------------------- |
| One day, all stores   | 1,895 ms  | 256 ms           | 411 ms           | 446 ms                              |
| One day by hour       | 1,759 ms  | 276 ms           | 396 ms           | 394 ms                              |
| One day by product    | 2,699 ms  | 227 ms           | 393 ms           | 420 ms                              |
| One day by tax        | 861 ms    | 295 ms           | 252 ms           | 238 ms                              |
| One week of one store | 61,994 ms | 2,748 ms         | 479 ms           | 443 ms                              |
| One year by day       | 57,555 ms | 2,256 ms         | 1,693 ms         | 1,671 ms                            |
| One year by product   | 21,391 ms | 1,912 ms         | 1,096 ms         | 1,090 ms                            |

Building one store's week of summaries takes 1.2 seconds.

## What was found

- Most of the time before went to the view, not to missing indexes: `rpt.SalesEntry` joined each order twice and read the taxes of every restaurant into a work table. It now groups the sold lines, and a seek hint keeps the taxes to the lines in question. The second column has this change too.
- Row-level security costs nothing that can be measured once the view is right. Before, it made the week take 62 seconds instead of 38. The columnstore indexes are used with it as well.
- For a single day the columnstore indexes are up to 0.2 seconds slower than the covering indexes alone, because the server picks them for the lines. They stay, since a year is faster with them, and the reports are to read only today and yesterday from the orders (#338).
- Placing an order and moving it through its four statuses takes 13 to 20 ms before and 13 to 26 ms after, with the first run of each the noisiest. No difference can be told.
- The indexes for a store's trading days and for the lines of an order are existing indexes with more columns in them, so orders have only the columnstore index more to keep.

## To keep in mind

- Prices with tax inside take more work: the tax of each line is looked up. That wasn't measured here, but it is in [the benchmarks](benchmarks.md), which also have the refund and discount reports.
- With the limits of the planned server, 2 CPUs and 2,500 MB, a live year of sales by day takes about 6 seconds, and the columnstore indexes no longer make that faster ([benchmarks](benchmarks.md)).
- A query for all stores should name them: the index starts with the restaurant and the store, so a day alone can't be looked up in it.
- The products of combos need the combo each line came in. That join is a seek, and its column is in the columnstore index since #377; without either, one day of one store took 2.5 times as long on 200,000 orders. With both it takes as long as before (0.16 against 0.15 seconds).
- The migration holds a lock on orders until it is done, also where indexes are built online, because it replaces an index in the same transaction.
