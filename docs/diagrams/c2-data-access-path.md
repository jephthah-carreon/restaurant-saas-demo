# C2 Data access path and database logins

How code reaches the database. Nothing opens a connection except the connection factory, and row-level security fails closed when the session context has no tenant.

**Decisions:** D6.1, D6.2, D6.5, D9.1, D5.3, D13.1, D25.8, [ADR-0022](../adr/0022-a-database-of-its-own.md)
**Key:** blue = our code · grey = SQL logins · yellow = database

```mermaid
flowchart LR
    classDef ours fill:#A0C4FB,stroke:#6A8BBF,color:#14315E
    classDef db fill:#FFE86D,stroke:#CBB333,color:#574900
    classDef login fill:#DDDDD8,stroke:#A8A8A0,color:#434339
    caller[Endpoint or job<br/>tenant set by the host or the job]:::ours
    factory[Connection factory<br/>the only way to open a connection,<br/>for EF Core, the app lock and health checks]:::ours
    catalog[Tenant catalog<br/>TenantPlacement: which database]:::ours
    subgraph logins[Four SQL logins]
        l1[Tenant API<br/>app and identity read and write<br/>ops without DELETE<br/>audit INSERT and SELECT only<br/>no schema changes]:::login
        l2[Platform API - in rls_cross_tenant<br/>reads across tenants;<br/>writes platform tables;<br/>audit INSERT and SELECT only;<br/>ends a tenant's sessions by procedure]:::login
        l3[Jobs - in rls_cross_tenant<br/>email delivery, session cleanup,<br/>retention; ends support sessions<br/>at their limit, adds notices;<br/>clears a visitor's restaurant<br/>away by procedure]:::login
        l4[Migrations - in rls_cross_tenant<br/>schema changes and data steps,<br/>migration bundle only]:::login
    end
    ctx[On connection open:<br/>sp_set_session_context TenantId,<br/>read_only = 1]:::ours
    subgraph sql[SQL Server]
        rls[RLS predicate on every TenantId table:<br/>TenantId matches session context<br/>OR IS_MEMBER rls_cross_tenant]:::db
        main[(Main database<br/>schemas: app, identity, platform,<br/>audit, rpt, ops)]:::db
        perf[(Performance database<br/>one restaurant,<br/>same schema, logins and RLS)]:::db
    end
    caller --> factory
    factory -->|which database| catalog
    factory -->|login by host and caller| logins
    logins --> ctx
    ctx --> rls
    rls --> main
    rls --> perf
```

## As built at M1

- [`SqlConnectionFactory`](../../apps/api/src/Demo.Data/Connections/SqlConnectionFactory.cs) is the only code that opens connections; architecture tests fail on any other. [`TenantSessionInterceptor`](../../apps/api/src/Demo.Data/Connections/TenantSessionInterceptor.cs) sets the tenant on each connection.
- Each process connects as its own login from `ConnectionStrings:Demo`: the API as the tenant API login, the worker as the jobs login and the migrate container as the migrations login. Requests on the admin host switch to the platform API login (`ConnectionStrings:DemoPlatform`). [`db/provision.sql`](../../db/provision.sql) creates the logins and puts each in its role, and [`db/README.md`](../../db/README.md) explains them; the grants per schema are in the [`AddRowLevelSecurity`](../../apps/api/src/Demo.Data/Migrations/20261207174219_AddRowLevelSecurity.cs) migration.
- The catalog knows one database, `main`. The performance database came with M8, see below.

## As built at M2

- The platform API login may add audit entries ([`LetPlatformLoginAddAuditEntries`](../../apps/api/src/Demo.Data/Migrations/20261218020000_LetPlatformLoginAddAuditEntries.cs)): platform staff act on the platform chain (no `TenantId`), which the nightly verifier checks with the others. The start and end of a support session go on the tenant's own chain, so the tenant can see them. Like the other logins it can't change or remove an entry.
- Suspending or deleting a tenant ends its sign-in sessions through [`ops.EndTenantSessions`](../../apps/api/src/Demo.Data/Migrations/20261218030000_TenantTimeZoneAndSoftDelete.cs), which the platform API login may execute but not otherwise write `ops`. Only active tenants' hosts resolve, so a suspended or deleted tenant's storefront and back office answer 404.
- A support session on the tenant's host runs on the tenant API login, like the tenant's own staff ([`SupportHandoff`](../../apps/api/src/Demo.Data/Migrations/20261222010000_SupportHandoff.cs)). That login can read its own tenant's support sessions and change only their one-time handoff code and when they were last seen; the changes a session tries and is refused are recorded on the tenant's chain with the session's id. Once its admin allows changes (M2-B3), its writes covered by the Platform Support set go through as any member's would, on the same login and chain. The tenant login may also mark its own notices read and nothing else on them ([`SupportChangesAndNotices`](../../apps/api/src/Demo.Data/Migrations/20261223010000_SupportChangesAndNotices.cs)).
- Locking an account, resetting its MFA or signing it out ends the person's sessions in every tenant through [`ops.EndUserSessions`](../../apps/api/src/Demo.Data/Migrations/20261218040000_EndUserSessions.cs). Staff changes to tenant and account rows (Owner invites and changes, a new tenant's roles, lock and MFA reset) go through the tenant API login in a scope of their own (`TenantLoginScopes`), with the tenant in `SESSION_CONTEXT` where there is one, the way support sessions act (D6.5 (4)); the platform API login itself still writes only platform tables and the named procedures.
- The platform API login still may not read `ops.OutgoingEmail`, which holds live links. The health page counts emails through the view [`ops.OutgoingEmailState`](../../apps/api/src/Demo.Data/Migrations/20261220030000_JobRuns.cs), which has only each email's status and queue time, and the same migration lets the login read the list of applied migrations.

## As built at M4

- The worker clears a visitor's own demo restaurant away through [`ops.DeleteVisitorRestaurant`](../../apps/api/src/Demo.Data/Migrations/20261229120000_ClearVisitorRestaurants.cs). It is the only thing that deletes audit entries, always a whole chain, and it runs as `visitor_cleanup`, a database user nobody can sign in as. The jobs login may only execute it.

## As built at M5

- What counts as a sale or a refund is defined once, in the views [`rpt.SalesEntry`, `rpt.ProductEntry` and `rpt.TaxEntry`](../../apps/api/src/Demo.Data/Migrations/20261230010000_SalesFigures.cs). They read the orders, so row-level security on the tables covers them.
- [`SalesSummaries`](../../apps/api/src/Demo.Data/Reporting/SalesSummaries.cs) adds the views up per store and trading day in `rpt.SalesDay`, `SalesHour`, `ProductDay` and `TaxDay`, which are under the policy themselves. The jobs login writes them and the API logins only read them. A job builds the days again on which an order or refund changed, every 15 minutes, and another builds the last 7 days again every day.
- The job finds the changes by row version, up to `MIN_ACTIVE_ROWVERSION()`: a change that is still being saved can have a lower row version than one that was already read, and would otherwise be passed over for good. `rpt.SummaryProgress` keeps how far it is, and moves only after a run in which every day was built.
- An order email a customer's details are in may be deleted by the tenant API login while it erases them; the jobs login does the same for restaurants that chose a number of days ([`CustomerErasing`](../../apps/api/src/Demo.Data/Customers/CustomerErasing.cs)).

## As built at M8

- [`TenantDatabaseInterceptor`](../../apps/api/src/Demo.Data/Connections/TenantDatabaseInterceptor.cs) points a restaurant's connection at the database its placement names, just before it opens. A connection without a restaurant, and every one on the platform API login, stays in the main database.
- The performance database is made by the Compose profile `performance` ([`db/README.md`](../../db/README.md)). `db/provision.sql` also lets the tenant API login read query plans there and nowhere else, which the performance page needs to count the rows read.
- The admin app refuses to show or change a restaurant's data in another database (`tenant.own_database`). Its audit log shows only what the main database keeps about such a restaurant, such as a suspension. The restaurant's own entries, and its worker's jobs, are not in the admin app.
- **A restaurant with its own database has to be read-only for now.** [ADR-0022](../adr/0022-a-database-of-its-own.md) names what isn't supported, but two parts are missing there, and both would lose something if the restaurant took orders:
  - The outbox dispatcher runs only for the main database, so its order and menu changes would reach no open page.
  - A payment provider's message is matched to a restaurant in the main database. A payment of such a restaurant isn't found there, so it is answered as "not ours" and not sent again. The job for unpaid orders would settle it, up to 30 minutes later.
- While its database can't be reached, staff can't suspend or delete such a restaurant, since its sessions are ended there first.

## What the audit log keeps, and what its chain proves

- Erasing a customer empties their details on the customer and the orders, not in the log, which is append-only. Columns marked as personal data are hidden in it. What stays is the reason staff gave for a discount, and the internet address and browser an order was placed from.
- The chain shows an entry that was edited, inserted or removed before the last one. It can't show that the newest entries were removed, because nothing outside the log keeps a chain's length ([`AuditChainVerifier`](../../apps/api/src/Demo.Data/Audit/AuditChainVerifier.cs)). [ADR-0012](../adr/0012-audit-hash-chain.md) says more than that. No app login may delete entries, so this takes a database owner.
