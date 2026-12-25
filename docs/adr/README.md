# Architecture decision records

Each file records one architecture decision: the problem, what was chosen, the options that lost and what the choice costs. New records start from [template.md](template.md).

## Rules

- One file per decision, `NNNN-title.md`, one to two pages.
- A record is written in the milestone that builds its decision, as **Accepted**. A decision not built yet is **Proposed**.
- A record's content is never edited. A later change is a new record that supersedes the old one. The status line is the only part that changes: Proposed becomes Accepted, or an old record gets "Superseded by" and a link.
- Each record lists the decision rows (D#) and research notes (R#) behind it. They come from the project's planning notes, which aren't in this repository yet.
- The project is built in milestones: M0 is the foundation (repository, CI, local stack), M1–M5 add the product features, M6 takes the demo live on a public domain, and M7–M8 add later features. "M1" next to a record is the milestone that builds it.

## Index

| ADR                                                  | Decision                                                                     | Status                                         |
| ---------------------------------------------------- | ---------------------------------------------------------------------------- | ---------------------------------------------- |
| [0001](0001-monorepo.md)                             | One monorepo with pnpm workspaces and one .NET solution                      | Accepted                                       |
| [0002](0002-deployables.md)                          | Deployables: one API with route groups, a worker, four static apps           | Accepted                                       |
| [0003](0003-concrete-handlers.md)                    | Vertical slices with concrete handlers; no mediator library                  | Accepted                                       |
| [0004](0004-tenancy-and-row-level-security.md)       | Shared database with `TenantId`, query filters and row-level security        | Accepted                                       |
| [0005](0005-identity-and-tenant-host-cookies.md)     | ASP.NET Core Identity with a cookie per tenant host                          | Accepted                                       |
| [0006](0006-permission-catalogue.md)                 | Permission catalogue in code, roles in the database                          | Accepted                                       |
| [0007](0007-signalr-and-a-transactional-outbox.md)   | SignalR and a transactional outbox for realtime updates                      | Accepted                                       |
| [0008](0008-reporting-in-the-order-database.md)      | Reports from the order database: views, columnstore and summary tables       | Accepted                                       |
| [0009](0009-jobs-in-the-api-host.md)                 | Background jobs in the API host                                              | Superseded by [0020](0020-jobs-in-a-worker.md) |
| [0010](0010-generated-api-client.md)                 | A generated TypeScript client: openapi-typescript and openapi-fetch          | Accepted                                       |
| [0011](0011-test-stack.md)                           | Test stack and quality gates                                                 | Accepted                                       |
| [0012](0012-audit-hash-chain.md)                     | Audit capture with a per-tenant hash chain                                   | Accepted                                       |
| [0013](0013-etags-on-rowversion.md)                  | Optimistic concurrency with ETags on `rowversion`                            | Accepted                                       |
| [0014](0014-money-in-minor-units.md)                 | Money in integer minor units, largest-remainder rounding                     | Accepted                                       |
| [0015](0015-two-platform-stripe-accounts.md)         | Payments through two platform Stripe accounts                                | Accepted                                       |
| [0016](0016-hosting.md)                              | Hosting: local first, then one VPS behind Cloudflare with SQL Server Express | Proposed                                       |
| [0017](0017-vendors-behind-capability-interfaces.md) | Outside vendors behind capability interfaces                                 | Accepted                                       |
| [0018](0018-support-access.md)                       | Support access through visible, audited sessions                             | Accepted                                       |
| [0019](0019-menu-model.md)                           | Menu model: master menu with store overrides                                 | Accepted                                       |
| [0020](0020-jobs-in-a-worker.md)                     | Background jobs as plain classes, run by a worker container                  | Accepted                                       |
| [0021](0021-combos.md)                               | Combos: a menu item made of menu items, with its price on the parts          | Accepted                                       |
| [0022](0022-a-database-of-its-own.md)                | A restaurant in a database of its own                                        | Accepted                                       |
