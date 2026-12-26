# A3 Deployment: local now, VPS from M6

Where each container runs: locally, in CI, and in production.

**Decisions:** D19.1, D18.1, D25.7, D25.8, D20.1
**Key:** green = people · blue = ours · grey = outside services

```mermaid
flowchart LR
    classDef person fill:#B3E65F,stroke:#84AC43,color:#2F440B
    classDef ours fill:#A0C4FB,stroke:#6A8BBF,color:#14315E
    classDef ext fill:#DDDDD8,stroke:#A8A8A0,color:#434339
    subgraph local[Local now: your machine]
        lbrowser(["Browser on demo.localhost hosts"]):::person
        lcaddy[Caddy with its local certificate<br/>demo.localhost, slug.demo.localhost,<br/>admin.demo.localhost,<br/>media.demo.localhost]:::ours
        lspa[Four SPAs<br/>Vite dev servers, or builds<br/>APP_SERVING dev or static]:::ours
        lapi[Demo.Api]:::ours
        lworker[Demo.Worker]:::ours
        lmigrate[Migrate one-shot<br/>EF Core migration bundle]:::ours
        lsql[(SQL Server Developer<br/>Express via MSSQL_PID)]:::ours
        lmail[Mailpit]:::ext
        laspire[Aspire dashboard]:::ext
        lstripe[Stripe CLI<br/>forwards test webhooks]:::ext
        lbrowser --> lcaddy
        lcaddy --> lspa
        lcaddy --> lapi
        lmigrate --> lsql
        lapi --> lsql
        lworker --> lsql
        lworker --> lmail
        lapi -->|telemetry| laspire
        lworker -->|telemetry| laspire
        lstripe --> lapi
    end
    subgraph ci[CI: GitHub Actions]
        citests[Integration tests<br/>Testcontainers: SQL Server Express<br/>on the Compose file's image]:::ours
        cie2e[E2E: Caddy and what it depends on, from Compose<br/>serves the built apps, smoke tenants seeded]:::ours
        ghcr[From M6: API and worker images<br/>pushed to GHCR by commit SHA]:::ours
    end
    subgraph prod[Production from M6: IONOS VPS behind Cloudflare]
        cf[Cloudflare<br/>proxied wildcard, Origin CA,<br/>edge rate limits, Turnstile]:::ext
        pcaddy[Caddy with Origin CA certificate]:::ours
        pspa[Four SPA builds<br/>one folder per release]:::ours
        papi[Demo.Api]:::ours
        pworker[Demo.Worker]:::ours
        psql[(SQL Server Express<br/>memory and CPU capped)]:::ours
        r2[Cloudflare R2<br/>media and nightly backups]:::ext
        presend[Resend]:::ext
        pstripe[Stripe test mode]:::ext
        graf[Grafana Cloud]:::ext
        cf --> pcaddy
        pcaddy --> pspa
        pcaddy --> papi
        papi --> psql
        pworker --> psql
        papi -->|menu images| r2
        pworker -->|backups| r2
        pworker -->|email| presend
        papi -->|payments| pstripe
        pstripe -->|signed webhooks| cf
        papi -->|telemetry| graf
        pworker -->|telemetry| graf
    end
    local -->|push and PR| ci
    ci -->|deploy on merge to main, from M6| prod
```

## As built at M0

- **Local:** [`docker-compose.yml`](../../docker-compose.yml) runs SQL Server (`MSSQL_PID`, Developer by default), Mailpit, the Aspire dashboard, the one-shots that prepare the database (SQL init, the EF Core migration bundle and the seed, see [A2](a2-containers.md)), the API, the worker and Caddy. The Vite dev servers run on the host (`pnpm dev`), outside Compose, and Caddy proxies to them. Since M1 the worker sends email through Mailpit. The Stripe CLI is only needed to try payments with Stripe keys; without them the stack uses the test provider, which has no webhooks.
- **CI:** [`.github/workflows/pr.yml`](../../.github/workflows/pr.yml) runs its jobs side by side, each only when its area changed. The .NET job checks format and the OpenAPI documents, runs the unit and architecture tests, and builds the API, worker, migrate and seed images without pushing them. Two .NET integration jobs share the integration tests (Testcontainers on SQL Server Express). The web job lints, type-checks, tests and builds the apps. The E2E job starts Caddy and the services it depends on from Compose (SQL Server Express, the one-shots, the API and the worker; Caddy serves the built apps), seeds two smoke tenants and a small performance restaurant, and runs Playwright against them.
- **Production:** not built. The hosting choice is [ADR-0016](../adr/0016-hosting.md), Proposed until go-live (M6).
