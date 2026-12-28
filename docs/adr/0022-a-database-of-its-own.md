# ADR-0022: A restaurant in a database of its own

- **Status:** Accepted; only for a read-only restaurant so far, see [C2](../diagrams/c2-data-access-path.md#as-built-at-m8)
- **Date:** 2026-12-26
- **References:** D6.2, D6.3, D13.1, D8.1

## Context

[ADR-0004](0004-tenancy-and-row-level-security.md) puts all restaurants in one database and leaves a way to move a large one out. The performance page is the first that needs it. It reads a restaurant with a million orders in slow ways on purpose. In the shared database those orders would take most of the memory and disk, and the planned nightly reset and every migration would have to deal with them.

## Decision

**The catalog's placement decides which database a restaurant's connections open. Big Data Bistro, the performance restaurant, has its own on the same server.**

- **Routing:** `TenantPlacement.DatabaseKey` names a connection string. Just before EF Core opens a connection for a restaurant, an interceptor points it at that database. Feature code knows nothing about it. Without a restaurant, and on the platform login, a connection stays in the main database, which holds the catalog.
- **The same everywhere else:** the second database has the same migrations, logins and row-level security. A restaurant alone in its database is still filtered by its `TenantId`.
- **Its own worker:** a second worker runs the jobs of that database. The app lock that keeps a job from running twice is held in each database, so the two don't wait for each other.
- **Made by a Compose profile:** `performance` makes, migrates and fills the database, then adds the restaurant to the catalog when its summaries are built ([`db/README.md`](../../db/README.md)).
- **Read-only:** its placement says `ReadOnly`, so nobody changes the orders that the numbers are measured on, and it has no storefront.
- **What costs a lot is held back:** only a restaurant in that database has the permission `performance.run`, held there by the custom role Analyst. One comparison runs at a time in the whole app, a query stops after 60 seconds, and a result is given again for half an hour. The report of refunds and discounts has no summary, so there all visitors together read it ten times a minute, one after the other.

[C2](../diagrams/c2-data-access-path.md) and [A2](../diagrams/a2-containers.md) draw it.

## Not supported there

- **The admin app** reads and writes the main database. For such a restaurant it shows what the catalog has, can suspend it, and refuses the rest with `tenant.own_database`. (Big Data Bistro itself can't be suspended, like the demo's other shared restaurants.) A support session can't open it either.
- **Figures across restaurants** leave it out.
- **Accounts and job runs** are kept in each database. The admin app doesn't list or lock the accounts in the second one, and its health page doesn't show that worker's jobs.
- **Moving a restaurant** from one database to another isn't built. The IDs are unique across databases, so the restaurant's own rows could be copied as they are. Accounts would have to be matched by email.
- **A transaction over both databases** isn't possible. Suspending ends the sessions in the restaurant's database first: if the rest fails, its people only have to sign in again.

## Options considered

- **A second database on the same server, chosen by the catalog (chosen).** Uses the seam that was there, and shows that it works. The size is kept apart, but processors and memory are still shared.
- **The million orders in the shared database.** Nothing to build. But that database would be 7 GB larger, every backup and migration slower, and the demo's own restaurants would compete with it for 1.4 GB of memory.
- **A second server.** Keeps the load apart as well, for the price of a second machine. The limits above are enough for a demo.
- **A connection string for the performance page only.** Less to build, but then the page would measure code that no restaurant uses.

## Trade-offs

- Every migration runs once for each database. The app starts when the main one is done, so after an update the profile has to run again, or the pages of the performance restaurant can fail.
- A slow comparison still takes processor time from the other restaurants. Two processors are all that the planned server gives SQL Server, so the real limits are that only one runs at a time and a query stops after a minute.
- Row-level security costs little in the reports: up to 20% on live reads and a few milliseconds on the summaries ([benchmarks](../benchmarks.md)). So it stays on where one restaurant is alone, and one set of code serves both.

## Consequences

- Another large restaurant needs a database key, a connection string and a worker, and code only for the key.
- Platform features have to say what they do for a restaurant whose data they can't reach.
- Revisit this when several restaurants have their own database: the admin app would then need to ask each one, and the migrations a list to go through.
