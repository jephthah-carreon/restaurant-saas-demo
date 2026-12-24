# B3 Slice anatomy

What one feature slice is made of, and how callers other than HTTP reach the same code. Tenant isolation and audit live in EF Core filters and interceptors, so every caller gets the same protection.

**Decisions:** D5.1, D5.3, D5.8, D6.1, D22.2
**Key:** grey = callers · blue = our code · yellow = data layer

```mermaid
flowchart LR
    classDef caller fill:#DDDDD8,stroke:#A8A8A0,color:#434339
    classDef ours fill:#A0C4FB,stroke:#6A8BBF,color:#14315E
    classDef data fill:#FFE86D,stroke:#CBB333,color:#574900
    subgraph callers[Callers]
        http[HTTP request<br/>after the pipeline]:::caller
        job[Worker job<br/>runs as a System actor;<br/>sets the tenant per row,<br/>or reads across tenants]:::caller
        outbox[Outbox dispatcher<br/>runs the message handler]:::caller
    end
    subgraph slice[One endpoint class, e.g. InviteEndpoints]
        ep[Map method<br/>route, access, filters,<br/>OpenAPI metadata]:::ours
        h[Handler method<br/>static, injected services,<br/>TypedResults]:::ours
    end
    dom[Domain rules<br/>on the entities]:::ours
    ext[Outside-service interface<br/>e.g. IEmailSender]:::ours
    ctx[DemoDbContext<br/>named tenant and store filters,<br/>reads project to DTOs]:::data
    ic[SaveChanges interceptors<br/>stamp TenantId, standard columns,<br/>audit before and after]:::data
    ob[Outbox or email row<br/>same transaction]:::data
    db[(SQL Server<br/>RLS on every tenant table)]:::data
    http --> ep
    ep -->|validated request record| h
    h --> dom
    h --> ctx
    job --> ctx
    job --> ext
    outbox --> ctx
    ctx --> ic
    ic --> ob
    ic --> db
    ob --> db
```

## As built at M1

- Each endpoint's handler is a static method in its endpoint class in Demo.Api, for example [`InviteEndpoints.cs`](../../apps/api/src/Demo.Api/Auth/InviteEndpoints.cs). A handler moves to its own class in Demo.Features when a caller other than HTTP needs it ([ADR-0003](../adr/0003-concrete-handlers.md)). The first is [`MenuResolver`](../../apps/api/src/Demo.Features/Menus/MenuResolver.cs) (M3): the storefront and the pricing of orders both read it.
- Jobs live in Demo.Jobs and work on the context directly, as a System actor under the jobs login. [`EmailDeliveryJob`](../../apps/api/src/Demo.Jobs/EmailDeliveryJob.cs) sets each email's tenant before it sends through `IEmailSender`; the cleanup jobs read across tenants with `IgnoreTenantFilter()`.
- Since M4, [`PaymentWebhookEndpoints`](../../apps/api/src/Demo.Api/Webhooks/PaymentWebhookEndpoints.cs) finds the tenant by our own payment row, then opens a scope for that tenant with a `System: stripe` actor. The work itself has classes of its own in Demo.Features, such as [`Checkout`](../../apps/api/src/Demo.Features/Ordering/Checkout.cs) and [`PaymentEvents`](../../apps/api/src/Demo.Features/Payments/PaymentEvents.cs): the webhook and the test provider share the second, and the rules of the first are long and no part of HTTP.
