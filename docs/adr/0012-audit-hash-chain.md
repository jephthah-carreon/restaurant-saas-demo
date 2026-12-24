# ADR-0012: Audit capture with a per-tenant hash chain

- **Status:** Accepted
- **Date:** 2026-12-16
- **References:** D1.2l, D1.2n, D5.3, D6.5, R2

## Context

Restaurants need to know who changed a price, refunded an order or granted a role, and support staff acting inside a tenant must leave a trail. The log has to be trustworthy against an Owner covering their tracks, a bug, or a leaked connection string. Bulk updates and raw SQL bypass EF Core's change tracking, so a log built only on tracked changes would have holes.

## Decision

**A hybrid capture into one `audit.AuditLog` table, append-only, with a tamper-evident hash chain for each tenant.**

1. **Field changes:** a hand-written EF Core `SaveChangesInterceptor` records the before and after values of audited fields in the same transaction as the change.
2. **Business intent:** `IAuditWriter` records actions that carry meaning beyond the row change, such as a refund with its reason, a refused write, or a support event.
3. **Bulk writes:** `ExecuteUpdate`, `ExecuteDelete`, raw SQL and bulk copy must go through a wrapper that writes one summary entry. An architecture test fails the build on a bulk write outside it; the few tables the log doesn't cover (sessions, outbox, demo staff) are on its allowlist.

All three read one scoped, immutable `IAuditContext`. HTTP middleware, the scheduled-job runner or the outbox processor fills it (webhooks will get the same wrapper) with the actor, the tenant and the trace ID, and on a demo persona's session that session's ID, so visitors sharing a persona can be told apart (D7.2 (1)). Writing without it fails closed.

**Append-only:** there are no edit or delete endpoints. The app's database logins are never granted update or delete in the `audit` schema: all three can read and insert. The one way to delete is `ops.DeleteVisitorRestaurant`, a procedure the worker runs to clear a visitor's own demo restaurant away (D21.1 (4)). It runs as a database user without a login, refuses any other tenant, and takes the restaurant's whole chain, so no chain is left with a gap. The same transaction writes a checkpoint on the platform chain: how many entries went and the last one's hash. The reset of the shared demo restaurants and retention will follow the same pattern.

**Tamper evidence:** each entry has a sequence number in its tenant's chain (platform events have their own chain), the previous entry's hash, and an HMAC-SHA-256 of its fields. A version number on each entry names the list of fields its hash covers, so a new column (version 2 added the demo session ID) leaves older entries verifiable. The HMAC key lives outside the database and is named by a key ID, so it can rotate. A worker job verifies every chain once a day. Sequential GUIDs generated in the app mean IDs are known before saving.

## Options considered

- **Interceptor plus intent writer plus bulk wrapper, with an app-level chain (chosen).** The schema stays ours and covers every write path. The chain proves that nothing was removed or edited, even by someone with database access but without the key.
- **SQL Server ledger tables.** Built-in tamper evidence, but ledger rows can never be deleted, which rules out demo resets and retention. They also tie the design to SQL Server.
- **Temporal tables, triggers or change data capture.** These record what changed in a row, not who did it or why. Triggers can't see the application's actor.
- **An audit library** (Audit.NET and similar). Fine for field diffs, but intent entries, the bulk-write rule and the chain would still be custom.

## Trade-offs

- Writes to audited tables cost an extra insert in the same transaction.
- Each tenant chain is written in sequence, so audited writes in one tenant serialize briefly on the chain head. That's acceptable at restaurant scale.
- Losing the HMAC key means old entries can't be verified. Keys are kept outside the database, by ID, for that reason.

## Consequences

- Reports of "who did this" come from one table with one schema.
- Demo resets and retention (later milestones) must write checkpoint entries so the chain stays verifiable across deletions.
- An admin-app "verify now" button comes with the admin screens. Business-intent entries start with refunds and support events; in M1 `IAuditWriter` backs the bulk-write summaries.
- Revisit if audited writes in one tenant contend on the chain head, or if a managed tamper-evident store becomes cheaper than the chain.
