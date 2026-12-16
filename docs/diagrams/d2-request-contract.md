# D2 Request contract: edit a record

What the back-office app sends when it changes a record, and how it answers each refusal. Branches follow the pipeline order in [B2](b2-request-pipeline.md). Every update and delete sends `If-Match` (missing gives 428); creates send an `Idempotency-Key`, and refunds and paid-order cancels send both. The 412 dialog offers reload or compare, never overwrite.

**Decisions:** D5.2, D5.7, D5.8, D15.1, D14.1
**Key:** solid arrow = request · dashed arrow = response · branches marked _later_ arrive with the first edit endpoints

```mermaid
sequenceDiagram
    actor U as Manager
    participant B as Back-office SPA
    participant A as API
    participant D as SQL Server
    U->>B: Open a menu item
    B->>A: GET menu item, session cookie
    A->>D: Read, filtered by tenant, store scope and RLS
    A-->>B: 200, record + ETag v7 (later)
    U->>B: Change the price, Save
    B->>A: PUT menu item, If-Match v7 (later), X-XSRF-TOKEN
    alt Too many requests
        A-->>B: 429 request.rate_limited + Retry-After
        B-->>U: Try again shortly
    else Not from this origin, or the token is missing or stale
        A-->>B: 403 csrf.origin_refused or csrf.token_invalid
        B->>A: (token_invalid only) GET /api/auth/csrf-token, then the PUT once more
        B-->>U: Saved, or the error if refused again
    else Missing permission
        A-->>B: 403 permission.denied
        B-->>U: Not allowed message
    else Record outside the tenant or store scope
        A-->>B: 404 problem details
        B-->>U: Not found message
    else Request invalid
        A-->>B: 400 problem details with field errors
        B-->>U: Errors shown on the fields
    else If-Match missing (later)
        A-->>B: 428 problem details
        B-->>U: Reload the record and try again
    else Record unchanged since v7
        A->>D: UPDATE where RowVersion = v7, audit + outbox
        A-->>B: 200, new record + ETag v8 (later)
        B-->>U: Saved
    else Someone else saved first (later)
        A-->>B: 412 problem details
        B-->>U: Changed by someone else: reload or compare
    end
```

## As built at M1

- **Built:** the session cookie, rate limits with `Retry-After`, the CSRF checks with one retry after a fresh token ([`csrf.ts`](../../packages/api-client/src/csrf.ts)), the permission check, the tenant and store-scope 404s, and validation problems with field errors. The permission check runs before the tenant match, as in B2.
- **Later:** menu items arrive at M3, and the ETag, `If-Match`, 428 and 412 parts arrive with the first edit endpoints ([ADR-0013](../adr/0013-etags-on-rowversion.md)), as do idempotency keys. Every editable table already has the `RowVersion` column they will use.
