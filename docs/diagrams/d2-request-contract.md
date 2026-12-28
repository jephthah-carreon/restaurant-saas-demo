# D2 Request contract: edit a record

What the back-office app sends when it changes a record, and how it answers each refusal. Branches follow the pipeline order in [B2](b2-request-pipeline.md), then the handler's own checks. Every edit of a record and every archive sends `If-Match` (missing gives 428). Placing an order sends an `Idempotency-Key`, and a refund, with or without a cancel, sends both. After a 412 the form offers a reload, never an overwrite.

**Decisions:** D5.2, D5.7, D5.8, D15.1, D14.1
**Key:** solid arrow = request · dashed arrow = response

```mermaid
sequenceDiagram
    actor U as Manager
    participant B as Back-office SPA
    participant A as API
    participant D as SQL Server
    U->>B: Open a menu item
    B->>A: GET menu item, session cookie
    A->>D: Read, filtered by tenant, store scope and RLS
    A-->>B: 200, record + ETag v7
    U->>B: Change the price, Save
    B->>A: PUT menu item, If-Match v7, X-XSRF-TOKEN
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
    else Signed in to another tenant
        A-->>B: 404 problem details
        B-->>U: Not found message
    else Request invalid
        A-->>B: 400 problem details with field errors
        B-->>U: Errors shown on the fields
    else Record outside the store scope, or not there
        A-->>B: 404 problem details
        B-->>U: Not found message
    else If-Match missing
        A-->>B: 428 problem details
        B-->>U: Reload the record and try again
    else Record unchanged since v7
        A->>D: UPDATE where RowVersion = v7, audit + outbox
        A-->>B: 200, new record + ETag v8
        B-->>U: Saved
    else Someone else saved first
        A-->>B: 412 problem details
        B-->>U: Changed by someone else: reload
    end
```

## As built at M3

- **Built:** the session cookie, rate limits with `Retry-After`, the CSRF checks with one retry after a fresh token ([`csrf.ts`](../../packages/api-client/src/csrf.ts)), the permission check, the tenant 404 from the tenant match filter, the store-scope 404 from the handler's filtered query, and validation problems with field errors. The permission check runs before the tenant match, as in B2.
- **Built since:** the ETag, `If-Match`, 428 and 412 parts ([ADR-0013](../adr/0013-etags-on-rowversion.md)), first on platform tenants and devices (M2), then on the menu, store menus, opening hours and store taxes (M3).
- **Without `If-Match`:** changes that send the whole state and lose nothing when repeated: a menu's category order, a category's item order, marking something sold out or back in stock, and switches such as the security settings.
- **Idempotency keys (M4):** [`IdempotencyMiddleware`](../../apps/api/src/Demo.Api/Idempotency/IdempotencyMiddleware.cs) runs after the permission and CSRF checks, on endpoints that ask for a key. The same request gets the first successful answer again for 24 hours (a refusal changes nothing, so the request runs again), the same key on another request answers 409 `idempotency.key_reused`, and a repeat while the first is still at work answers 409 `idempotency.in_progress`. Erasing a customer empties the kept answers about their orders, so a repeat then answers 409 `request.conflict` and does nothing again.
- **Moving an order along (M4)** sends the status the page saw instead of `If-Match`, so a change elsewhere on the order, such as a refund, is no reason to refuse. When somebody was first, the answer is 409 `order.moved` with where the order is now ([E5](e5-order-lifecycle.md)).
- **Later:** comparing the two versions after a 412.
