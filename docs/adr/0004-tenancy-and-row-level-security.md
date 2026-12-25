# ADR-0004: Shared database with `TenantId`, query filters and row-level security

- **Status:** Accepted
- **Date:** 2026-12-16
- **References:** D6.1, D6.2, D6.4, D6.5, R9

## Context

Many restaurants share one deployment. One restaurant's data must never reach another, even when a developer forgets a `Where`, writes raw SQL, or runs a bulk update. Most SaaS products of this size use a shared database with a tenant column, and Microsoft's guidance is to start there. The demo also has to show that it could move a large tenant to its own database later.

## Decision

**One shared database and shared tables, with `TenantId` on every tenant-owned row.** Isolation comes in five layers:

1. **Resolution:** the host name picks the tenant, and the session's tenant must match it, or the request gets 404.
2. **EF Core named query filters** on every `ITenantOwned` entity. Only the data layer's own extensions turn a filter off, each by name: platform code turns off the tenant filter, and `IncludeArchived()` the archived one. A bare `IgnoreQueryFilters()` is banned by an architecture test. With no tenant set, a query on a tenant table throws instead of returning everything.
3. **The save interceptor** stamps `TenantId` on new rows and refuses writes to another tenant's rows. `TenantId` is a concurrency token, so a detached update matches only in its own tenant.
4. **Tests:** an isolation sweep calls every tenant-host endpoint with another tenant's IDs, including as a single-store member. Further tests check that every `TenantId` table is under the security policy, and that a pooled connection can't leak one tenant's context to the next.
5. **SQL Server row-level security:** each connection sets `SESSION_CONTEXT('TenantId')` read-only when it opens. The policy `platform.TenantIsolation` filters rows and blocks inserts and updates that cross tenants. It fails closed when no tenant is set.

**Four database logins:** the tenant API, the platform API, jobs, and migrations. Only the platform API, jobs and migrations logins belong to `rls_cross_tenant`. The bypass therefore depends on which login is connected, which application code can't change. The platform login reads across tenants but writes only platform tables. When platform staff change a tenant's or an account's rows (Owner changes, a new tenant's roles, locking an account), the API does it on the tenant login in a scope of its own, with that tenant set, so the same row-level security and the tenant's audit chain apply (note added in M2-A3).

**Store scope** works inside a tenant. A member works in all stores or in a list. Store-owned rows are filtered the same way, and another store's data answers 404.

**Hybrid seam:** a tenant catalog holds a placement for each tenant (database key, region). One connection factory opens every connection, EF Core's and raw SQL's alike. Today every placement is the main database; routing by placement arrives with the first second database (the performance tenant, M5). IDs are sequential GUIDs generated in the app, so they stay unique across databases. (Note added in M8: routing by placement is built, and the performance restaurant has its own database, see [ADR-0022](0022-a-database-of-its-own.md).)

## Options considered

- **Shared tables with layered isolation and RLS (chosen).** Cheapest to run and simplest to migrate. RLS catches what EF filters miss, such as raw SQL, `ExecuteUpdate` and bulk copy.
- **Database per tenant.** Strong isolation, but one migration run per tenant and many connection pools. Overkill for hundreds of small restaurants. The seam keeps it open for one large tenant (the performance tenant in M5).
- **Schema per tenant.** Has most of the costs of a database per tenant, and EF Core supports it poorly.
- **A tenancy library** (Finbuckle). Resolution by host is a few lines of code, and the real protection lives in the database layer anyway.

## Trade-offs

- Every tenant-owned table needs RLS wiring in the migration that creates it (`TenantRls.AddTable`). A test fails when one is missing.
- Platform and job code must say on purpose that it works across tenants, through the named filter and the login. That friction is the point.

## Consequences

- A missing filter in feature code is caught by the database. A missing tenant fails loudly.
- **Designed, not built:** a sharding library, split and merge, rebalancing, schema-per-tenant and multi-region. Tenants are labelled US or AU by region in the catalog only, on one server.
- Revisit when one tenant's load needs its own database: move it by changing its placement.
