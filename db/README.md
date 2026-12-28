# db

SQL that lives outside EF Core migrations: database logins and permissions, reporting builders and reconciliation queries.

## Logins and row-level security

[`provision.sql`](provision.sql) creates the database, the four logins and their users, and puts each user in its role. Run it as `sa` before the migrations; locally the `sql-init` service in `docker-compose.yml` does that on every start, and the integration tests run the same file. It also turns on read committed snapshot isolation, as Azure SQL does by default, so a report never waits for an order that is being saved. It sets nothing that a migration could own.

The migration `AddRowLevelSecurity` owns the rest: the roles, their permissions on each schema, and the row-level security policy `platform.TenantIsolation`. Rolling it back drops the roles with their members, so after migrating up again run `provision.sql` once more (locally, the next `docker compose up` does) to put the users back in their roles.

| Login               | Used by                                                | Role                                   | May change                                                                                                                                                                                                                                    |
| ------------------- | ------------------------------------------------------ | -------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `demo_tenant_api`   | Demo.Api                                               | `app_tenant_api`                       | `app` rows of the tenant in `SESSION_CONTEXT`; any `identity` row; inserts into `audit`, inserts and updates `ops`; when a visitor's restaurant was last used; a support session's hand-off and last-seen columns; marks a tenant notice read |
| `demo_platform_api` | Demo.Api on the admin host; tests seed tenants with it | `app_platform_api`, `rls_cross_tenant` | `platform` rows; reads every tenant's rows; inserts into `audit.AuditLog`; runs `ops.EndTenantSessions` and `ops.EndUserSessions`                                                                                                             |
| `demo_jobs`         | Demo.Worker                                            | `app_jobs`, `rls_cross_tenant`         | `app`, `ops` and `rpt` rows of every tenant; inserts into `audit`; ends support sessions at their limit and inserts the tenant notices; runs `ops.DeleteVisitorRestaurant`                                                                    |
| `demo_migrator`     | the migrate one-shot                                   | `db_owner`, `rls_cross_tenant`         | the schema, and every tenant's rows in data steps                                                                                                                                                                                             |

The app logins can't create, alter or drop tables. The `DenyAccountSecretsToOtherLogins` migration keeps restaurant account secrets with the tenant login: the platform and jobs logins can't read password hashes, security stamps, authenticator keys or passkeys, and the platform login can't read queued emails or reset links either, since those carry live sign-in links. The `LetPlatformLoginAddAuditEntries` migration lets the platform login add audit entries (platform staff's own actions, on the platform chain); no login can change or remove them itself. The `TenantTimeZoneAndSoftDelete` migration adds `ops.EndTenantSessions`, a procedure the platform login may run: it ends every open sign-in session of a tenant when staff suspend or delete it, without giving the login write access to `ops`. The `EndUserSessions` migration adds `ops.EndUserSessions`, which ends one person's open sessions in every tenant when staff lock the account, reset its MFA or sign it out. The `ClearVisitorRestaurants` migration adds `ops.DeleteVisitorRestaurant`, which only the jobs login may run: it deletes everything of one visitor's demo restaurant, audit entries included, and refuses any other tenant. It runs as `visitor_cleanup`, a database user without a login, so nobody can sign in with its rights. It finds the tables with a `TenantId` in the catalogue, so a new tenant table needs nothing here. The other writes staff make in a tenant (Owner invites and changes, a new tenant's roles) and to an account (lock, MFA reset) run on the tenant login in a scope of their own, with the tenant set where there is one, so row-level security and the tenant's audit chain apply.

**The tenant:** EF Core sets `SESSION_CONTEXT(N'TenantId')`, read-only, each time it opens a connection for a request with a tenant (`TenantSessionInterceptor`). With no tenant set, the tenant API login reads no tenant rows and can't write any. Members of `rls_cross_tenant` see every tenant; `sa` isn't one, so it sees none.

**Accounts:** the `identity` tables hold one account per person, shared by every tenant they belong to, so they have no `TenantId` and the policy doesn't cover them: the tenant API login can read and change any account. Tenant code reaches an account only through its `app.Membership` row (D7.1).

**Sessions:** `ops.UserSession` holds one row per sign-in on a tenant host, under the policy, so a tenant host sees only its own sessions. The tenant API login can't delete in `ops`: it revokes a session by setting `RevokedAtUtc`, and the worker's `ExpiredSessionsJob` deletes rows that ended more than a day ago, as the jobs login.

**A new endpoint on a tenant host:** `IsolationSweepTests` finds every back-office, storefront and auth endpoint at runtime and calls each with another tenant's IDs. An ID in the route must answer 404; the sweep fills it from a provider named after the route parameter, so a new parameter name needs one there. An endpoint with no ID in its route is listed either as a body-ID case, which must answer exactly as a made-up ID does, or as having no tenant IDs, with the reason. An endpoint whose request body has IDs is a body-ID case too, whatever its route has. Until then the sweep fails.

**A new tenant table:** a table with a `TenantId` column joins the policy in the migration that creates it, with `TenantRls.AddTable` after `CreateTable` (and `TenantRls.RemoveTable` before `DropTable` in `Down`). `RlsCoverageTests` fails until it does, unless the table is listed there as a platform catalog table. The catalog tables, `platform.TenantPlacement` and `platform.TenantHost`, are read to find a tenant before one is known, so they stay outside the policy; only the platform API login writes them.

**Changing a table under the policy:** the policy is schema-bound, so a migration that alters or drops a column the predicate reads, or drops the table, calls `TenantRls.RemoveTable` first and `TenantRls.AddTable` after.

**Data steps in migrations** run as `demo_migrator`, which is in `rls_cross_tenant`, so a backfill sees every tenant's rows. Being `db_owner`, it could turn the policy off anyway.

## A large restaurant to measure with

The seed program (`apps/api/src/Demo.Seed`) can fill a new, migrated database with one restaurant and years of orders, instead of the demo's restaurants. It needs both connection strings (`ConnectionStrings__Demo` and `ConnectionStrings__DemoPlatform`), `Seed__BaseDomain` and the audit signing key, as the `seed` service in [docker-compose.yml](../docker-compose.yml) has them. Then set these:

| Setting                    | Meaning                                                                 |
| -------------------------- | ----------------------------------------------------------------------- |
| `Volume__Orders`           | How many orders, such as 1000000. Without it the demo's seed runs.      |
| `Volume__Days`             | Over how many days (1096)                                               |
| `Volume__LastDay`          | The last day with orders (2026-12-24)                                   |
| `Volume__RandomSeed`       | Another number makes other orders; the same settings make the same ones |
| `Volume__PricesIncludeTax` | `true` for an Australian restaurant with the tax inside its prices      |

It refuses a database that has another restaurant, and leaves one that already has all the orders as it is. If it stops halfway, drop the database and start again.

### The performance restaurant

The performance page reads a restaurant like this, Big Data Bistro, in a database of its own (`DemoPerformance`), so its queries can't fill the main database or slow the other restaurants down by its size. A Compose profile makes it:

```sh
docker compose --profile performance up -d
```

1. `performance-init` and `performance-migrate` make the database, with the same logins, tables and row-level security as the main one. One right is added: the tenant API login may read query plans there (`SHOWPLAN`), to count the rows a query reads. With one restaurant in it, a plan tells nobody about another.
2. `performance-seed` fills it with `PERFORMANCE_ORDERS` orders (1,000,000 unless `.env` says otherwise).
3. `performance-worker` is a second worker, connected to this database only. Its first job builds the summaries of the reports.
4. `performance-register` waits for those summaries, then adds the restaurant to the main database's catalog, read-only: it has no storefront.

Running it again changes nothing. To make the restaurant with another number of orders, stop `performance-worker` and `api`, which keep connections open, drop `DemoPerformance` and run the profile again. The catalog keeps the restaurant, which has the same id each time; until the new one is ready, its host shows it half filled or gives errors.

If `performance-seed` refuses its database, the profile stops there, and `docker compose up -d` still starts the rest of the demo. After an update, run the profile again with `--build`: without it only the main database gets the new migrations. `docker compose --profile performance down` stops the second worker too; without the profile it goes on running.
