# ADR-0013: Optimistic concurrency with ETags on `rowversion`

- **Status:** Accepted
- **Date:** 2026-12-16
- **References:** D5.2, D14.1, R8

## Context

Two managers can edit the same menu item, store hours or role at the same moment, from different devices. Without a check, the last save silently wins and the first person's change is lost. Orders move through states that several people and the payment webhook can change. Counters such as promo usage limits and pickup-slot capacity must never go over their maximum under concurrent checkouts.

## Decision

**A strong ETag from each row's `rowversion`, with `If-Match` required on every update and delete.**

- Every write returns the new ETag. List items and realtime payloads carry `etag` too, and changing a child row bumps its parent's `rowversion`.
- A stale `If-Match` answers **412**, and a missing one answers **428**. `If-Match: *` is refused. The UI's conflict dialog offers "reload" or "compare", never an overwrite.
- **Order transitions** send `expectedStatus`. An illegal transition and a lost race answer 409 with different codes, and a retry to the state the order is already in answers 200. Refunds and cancelling a paid order also need an `Idempotency-Key`.
- **Counters** use a single conditional `UPDATE … WHERE Used < Max`, or a unique constraint, in the same transaction as the order. Two limits have no counter: pickup room and promo code uses are counted from the orders themselves while the order holds an application lock, so a cancelled or expired order gives its place back by itself.
- `ExecuteUpdate` ignores concurrency tokens, so code using it checks the rows affected. The database uses read committed snapshot isolation, as Azure SQL does by default.

**As of M1:** the `rowversion` column (`RowVersion`) is on every editable entity through the standard-columns convention (append-only tables such as the audit log, sessions and the outbox don't need one), and `TenantId` is a concurrency token. The only edit so far is the security settings toggle, an idempotent toggle that D5.2 exempts, so nothing sends ETags or checks `If-Match` yet, and read committed snapshot isolation isn't switched on yet (it is since M5, by `db/provision.sql`). The record becomes Accepted with the first edit endpoints.

## Options considered

- **ETags and `If-Match` on `rowversion` (chosen).** Follows RFC 9110 and RFC 6585, and matches how large public APIs handle concurrent edits. The database maintains the version, so the app can't forget to bump it.
- **Last write wins.** Simplest, and it loses data silently.
- **A version number in the request body.** Works, but invents a convention where HTTP already has one, and caches and clients can't see it.
- **Pessimistic locks.** Bad for a web app: a lock held across a user's think time blocks everyone else.

## Trade-offs

- Every update needs a prior read to get the ETag. The generated API client keeps it with the record, so screens don't have to.
- A conflict asks the person to reload or compare. That's more friction than overwriting, and it's the point.

## Consequences

- A suite of 17 concurrency tests (R8) arrives with the edit endpoints, including checks that "compare" shows the field differences and that a save after reload succeeds.
- Revisit if a screen needs field-level merging instead of record-level conflicts.
