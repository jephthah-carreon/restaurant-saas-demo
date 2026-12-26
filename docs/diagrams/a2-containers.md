# A2 Containers

The containers that make up the system, and what each talks to (C4 level 2). Outside services show the local stand-in first, then the production service.

**Decisions:** D3.1, D3.2, D6.2, D19.1, D19.2, D20.1, D22.2
**Key:** green = people · blue = our containers · grey = outside services (local stand-in, then production)

```mermaid
flowchart LR
    classDef person fill:#B3E65F,stroke:#84AC43,color:#2F440B
    classDef ours fill:#A0C4FB,stroke:#6A8BBF,color:#14315E
    classDef ext fill:#DDDDD8,stroke:#A8A8A0,color:#434339
    browser([Browser<br/>visitors, customers, staff]):::person
    subgraph runtime[Docker Compose: local now, VPS from M6]
        caddy[Caddy<br/>HTTPS, host routing,<br/>serves the four SPA builds,<br/>or proxies to Vite dev servers locally]:::ours
        subgraph spas[Static React SPAs]
            landing[Landing]:::ours
            storefront[Storefront<br/>only app loading Stripe.js]:::ours
            backoffice[Back office]:::ours
            admin[Admin]:::ours
        end
        api[Demo.Api<br/>.NET 10 minimal APIs<br/>route groups, SignalR hubs,<br/>outbox dispatcher]:::ours
        worker[Demo.Worker<br/>runs Demo.Jobs: summaries, resets,<br/>email, backups, hash-chain check]:::ours
        sqlinit[SQL init<br/>one-shot: creates the database<br/>and its logins]:::ours
        migrate[Migrate<br/>one-shot: applies the<br/>EF Core migrations]:::ours
        seed[Seed<br/>one-shot: adds the<br/>demo restaurants]:::ours
        maindb[(SQL Server<br/>main database)]:::ours
        perfdb[(Same SQL Server<br/>performance database)]:::ours
        perfworker[Second Demo.Worker<br/>for the performance database]:::ours
    end
    stripe[Stripe test mode]:::ext
    email[Mailpit locally,<br/>Resend in production]:::ext
    blobs[Local folder locally,<br/>Cloudflare R2 in production]:::ext
    otel[Aspire dashboard locally,<br/>Grafana Cloud in production]:::ext
    browser -->|HTTPS| caddy
    caddy -->|static files or dev servers| spas
    caddy -->|api, hubs, and health on the bare domain| api
    sqlinit -->|first| maindb
    migrate -->|after SQL init| maindb
    seed -->|after migrate, before the API starts| maindb
    api --> maindb
    api --> perfdb
    worker --> maindb
    perfworker -->|summaries| perfdb
    migrate -->|a second run, with the profile| perfdb
    api -->|payments and refunds| stripe
    stripe -->|signed webhooks via Caddy| api
    worker -->|sends from the outbox| email
    email -->|delivery and bounce webhooks via Caddy, production| api
    api -->|menu images| blobs
    worker -->|deletes unused images,<br/>nightly backups| blobs
    caddy -->|serves images locally| blobs
    api -->|telemetry| otel
    worker -->|telemetry| otel
```

## As built at M0

- **Caddy** routes the hosts and serves the apps: it proxies to the Vite dev servers running on the host (`APP_SERVING=dev`, the default), or serves the builds when started with [`deploy/docker-compose.static.yml`](../../deploy/docker-compose.static.yml), which sets `static` and mounts them. It sends `/api` and `/hubs` on every host to the API, plus `/health/live` and `/health/ready` on the bare domain ([`deploy/caddy/Caddyfile`](../../deploy/caddy/Caddyfile)).
- **The four apps** are hello pages with TanStack Router and Query.
- **Demo.Api** has the five route groups (storefront, backoffice, auth, platform, webhooks), the health checks and the OpenAPI documents. The outbox dispatcher runs in the API.
- **Demo.Worker** runs its scheduled jobs under a SQL app lock: since M1 these include email delivery, messaging retention and the daily audit chain check.
- **One SQL Server** container holds the main database, `Demo`. Three one-shot containers prepare it in order: **sql-init** creates the database and the logins, **migrate** applies the EF Core migrations, and **seed** adds the demo restaurants. The API starts after seed, the worker after migrate. The API's ready check fails while the database is missing. The performance database came with M8, see below.
- **Mailpit** and the **Aspire dashboard** run in Compose; the API and the worker send telemetry to the dashboard.
- **Since M4** both hubs run in the API ([D3](d3-realtime.md)), and the API and the worker can call Stripe ([E4](e4-checkout-and-payment.md)). The local stack uses the test provider, which calls nobody.
- Since M3 the API keeps menu photos in the `media` volume, which Caddy serves read-only on `media.{base domain}` beside the preset dish images from [`deploy/media/presets`](../../deploy/media/presets), and the worker deletes photos no item has shown for 7 days; Cloudflare R2 and the backups come at M6: the preset images have to be copied to R2 with the photos, because the API puts both on the same host. Since M1 the worker sends email through Mailpit, and demo mail stays in the app ([B4](b4-outside-services.md)).
- **Since M8** the Compose profile `performance` adds a second database on the same SQL Server, `DemoPerformance`, with one restaurant of a million orders, and a second worker for it ([ADR-0022](../adr/0022-a-database-of-its-own.md)). Without the profile the rest of the stack runs as before.
