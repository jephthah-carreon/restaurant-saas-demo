# B2 Request pipeline

The order every API request goes through, from the proxy to the saved change. Order matters: a request for an unknown or private tenant host stops at host resolution with a 404, before anything signs in.

**Decisions:** D5.5, D5.7, D6.1, D8.3, D25.4
**Key:** blue = middleware (every request) · yellow = endpoint filters and the access check · green = handler and save

```mermaid
flowchart TB
    classDef mw fill:#A0C4FB,stroke:#6A8BBF,color:#14315E
    classDef filter fill:#FFE86D,stroke:#CBB333,color:#574900
    classDef work fill:#B3E65F,stroke:#84AC43,color:#2F440B
    subgraph middleware[Middleware: every request]
        direction LR
        m1[1 Forwarded headers<br/>from Caddy's network only]:::mw
        m2[2 Exception handler and status pages<br/>problem details + trace ID]:::mw
        m3[3 Routing<br/>picks the endpoint]:::mw
        m4[4 Rate limits<br/>per IP, plus sign-in policies]:::mw
        m5[5 Host resolution<br/>TenantHost lookup, else 404]:::mw
        m6[6 Authentication<br/>scheme chosen by host]:::mw
        m7[7 Authorization<br/>signed in, else 401]:::mw
        m8[8 Audit context]:::mw
        m9[9 CSRF defences]:::mw
        m1 --> m2 --> m3 --> m4 --> m5 --> m6 --> m7 --> m8 --> m9
    end
    subgraph filters[Access check and endpoint filters]
        direction LR
        f1[10 Endpoint access<br/>permission or all stores, else 403;<br/>sets the store scope]:::filter
        f2[11 Tenant match<br/>session tenant = host tenant, else 404]:::filter
        f3[12 Validation<br/>else 400]:::filter
        f1 --> f2 --> f3
    end
    subgraph work[Handler and save]
        direction LR
        h1[13 Handler<br/>calls domain methods]:::work
        h2[SaveChanges<br/>tenant stamp, standard columns,<br/>store scope, audit and outbox<br/>in one transaction]:::work
        h3[Typed result]:::work
        h1 --> h2 --> h3
    end
    middleware --> filters
    filters --> work
```

## As built at M1

- The order is the one in [`Program.cs`](../../apps/api/src/Demo.Api/Program.cs). OpenTelemetry traces every request through its ASP.NET Core instrumentation rather than a middleware step. Routing runs before the rate limiter so that sign-in limits can be set per endpoint ([`RateLimits.cs`](../../apps/api/src/Demo.Api/RateLimiting/RateLimits.cs)).
- The access check (step 10) is a middleware that reads each endpoint's declared access ([`EndpointAccess.cs`](../../apps/api/src/Demo.Api/Access/EndpointAccess.cs)). It lets a session from another tenant through, so that the tenant match filter answers 404 rather than 403. The tenant match is an endpoint filter on the tenant route groups ([`TenantMatchFilter.cs`](../../apps/api/src/Demo.Api/Tenancy/TenantMatchFilter.cs)), and validation is ASP.NET Core's own.
- The save step is the interceptors in [`Demo.Data/Interceptors`](../../apps/api/src/Demo.Data/Interceptors).

## As built at M8

- Every response names its trace in `traceparent`, set before the first step.
- After the access check, `UseIdempotencyKeys` answers a repeated order or refund with the first answer ([`Program.cs`](../../apps/api/src/Demo.Api/Program.cs)).
- The access check also refuses a support session the endpoints it may not use. More endpoint filters follow the tenant match ([`ApiRouteGroups.cs`](../../apps/api/src/Demo.Api/Endpoints/ApiRouteGroups.cs)): on the back office, one for a read-only restaurant and one for the text a visitor may type; on the admin API, one for the restaurants a visitor may change and one for the restaurant with a database of its own.
- Edit endpoints send an ETag and expect it back in `If-Match` ([ADR-0013](../adr/0013-etags-on-rowversion.md)).
- Later: finer rate limits for visitor sessions (M6).
