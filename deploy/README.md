# deploy

Caddyfile, Docker Compose overrides and infrastructure-as-code for hosting. The local stack itself is `docker-compose.yml` at the repo root.

## Run locally

**Prerequisites:** Docker Desktop on WSL 2. Docker Engine on Linux works in static mode only (below): in dev mode Caddy can't reach the dev servers, which listen on `127.0.0.1`. The CA trust step is Windows-only.

1. `cp .env.example .env` and set the seven values Compose needs: `MSSQL_SA_PASSWORD`, the four `DEMO_*_PASSWORD` values, and the two keys `AUDIT_CHAIN_KEY` and `TABLE_LINK_KEY` (`openssl rand -base64 32` makes one).
2. `docker compose up -d --wait`

| Service          | From this machine            | From other containers                                   |
| ---------------- | ---------------------------- | ------------------------------------------------------- |
| SQL Server 2025  | `127.0.0.1,1433` (user `sa`) | `sql:1433`                                              |
| Mailpit          | http://127.0.0.1:8025        | SMTP `mailpit:1025`                                     |
| Aspire dashboard | http://127.0.0.1:18888       | OTLP `dashboard:18889` (gRPC), `dashboard:18890` (HTTP) |
| API              | through Caddy (below)        | `api:8080`                                              |
| Worker           | none                         | none (runs scheduled jobs)                              |

Every port is published on `127.0.0.1` only, so nothing is reachable from the network. Mailpit and the dashboard have no sign-in, so each also accepts only its own host names (`MP_ALLOWED_HOSTS`, `AllowedHosts`): a web page that points another name at 127.0.0.1 (DNS rebinding) gets 403 or 400.

**SA password:** SQL Server sets it only when the `sql-data` volume is first created; changing `.env` afterwards doesn't change it, and the healthcheck then fails. To change it, run `ALTER LOGIN sa WITH PASSWORD = '…'` while the stack is up and then update `.env`, or delete the volume with `docker compose down -v` (this deletes the data).

**Database logins:** the one-shot `sql-init` service runs [`db/provision.sql`](../db/provision.sql) as `sa` on every start. It creates the `Demo` database if it is missing and the four logins, turns on read committed snapshot isolation (the first time, that ends every open connection) and sets the passwords from `.env`, so changing a `DEMO_*_PASSWORD` takes effect at the next `docker compose up`. The migrate one-shot then connects as `demo_migrator`; the seed one-shot adds the demo tenants, stores, personas and test accounts that are missing, as `demo_platform_api` and `demo_tenant_api`, and changes no row that exists except to give an older persona membership its key; then the API as `demo_tenant_api` (and as `demo_platform_api` for requests on the admin host) and the worker as `demo_jobs`; [`db/README.md`](../db/README.md) says what each may do. Under row-level security `sa` sees no tenant rows: to look at them from a SQL client, sign in as `demo_jobs`.

**Seeded accounts:** Harbor Grill (`harbor-grill`, US: Chicago and Austin stores) and Sunrise Noodle Bar (`sunrise`, AU: Sydney store) get demo personas with no password (`{persona}@{slug}.example.test`, signed in through the demo handoff) and, when `SEED_US_OWNER_PASSWORD` and `SEED_PLATFORM_ADMIN_PASSWORD` are set in `.env`, two real-path test accounts: `us-owner@test-accounts.example.test` (Harbor Grill Owner) and `admin@test-accounts.example.test` (platform staff, which sets up MFA at its first sign-in). Names are placeholders (D1.7b). The seed only adds what is missing, so unlike the `DEMO_*_PASSWORD` values, changing a `SEED_*` password or `APP_BASE_DOMAIN` later doesn't change rows it already added.

**Rate limits:** the API limits requests per client address (D21.2): 300 a minute overall, 10 a minute at each sign-in step, demo persona sign-in 10 a minute and 30 an hour, demo admin sign-in 3 an hour, one demo restaurant of their own a day, photo uploads 20 a minute, cart prices 60 a minute, orders 5 a minute and 30 an hour, refunds 10 a minute, and 20 live connections open at once on each hub, 500 in all. Past a limit it answers 429 `request.rate_limited` with `Retry-After`. Those are the code defaults; this Compose file sets 10 times as many, 60 demo admin sign-ins an hour, 100 restaurants a day, and the same 500 live connections (`RateLimits__*` on `api`) so repeated end-to-end runs from one machine don't trip them. The counters are in memory and reset when the API restarts.

**Payments:** the stack uses the built-in test provider, which takes no money and needs no keys. To use Stripe's test mode, set `PAYMENTS_PROVIDER=Stripe` and the six `STRIPE_*` values; [`.env.example`](../.env.example) says where each comes from and which webhook addresses to register. With the test provider the API and the worker only start in demo mode (`DEMO_ENABLED=true`).

**Cookie keys:** the API's Data Protection keys, which encrypt the session, second-step and antiforgery cookies, are kept in the `api-keys` volume (`DataProtection__KeysPath`), so rebuilding or recreating the `api` container keeps everyone signed in. Removing the volume signs everyone out. Production (M6) also needs the keys protected at rest.

A service that crashes is started again (`restart: on-failure`), but nothing starts by itself with Docker Desktop.

The API reports healthy once `/health/live` answers (`dotnet Demo.Api.dll --probe`, since the image has no shell or curl); Caddy starts after that. The worker has no healthcheck: its log shows a heartbeat each interval. Run one worker per database: a job that loses its database connection loses its lock too and isn't stopped, so a second worker could run the same job beside it. `Jobs__{Name}__Interval` sets how often a job runs (`Jobs__EmailDelivery__Interval`), as `d.hh:mm:ss` and at most a day (`1.00:00:00`).

The API and the worker send traces, metrics and logs to the Aspire dashboard over OTLP. Caddy and the API share the `edge` network (`EDGE_SUBNET` in `.env`, default `172.29.10.0/24`); the API trusts `X-Forwarded-For` and `X-Forwarded-Proto` from that subnet only.

## App hosts over HTTPS

Caddy serves every app host on `127.0.0.1:443` with a certificate from its own local CA (`caddy/Caddyfile`). `*.localhost` names point at this machine in browsers and curl, so no hosts file entry is needed. Windows curl needs `--ssl-no-revoke`: the local certificates have no revocation endpoint to check.

| Host                                                | Serves                                             |
| --------------------------------------------------- | -------------------------------------------------- |
| `https://demo.localhost`                            | Landing                                            |
| `https://admin.demo.localhost`                      | Admin                                              |
| `https://media.demo.localhost`                      | Uploaded photos (`media` volume), preset images    |
| `https://{tenant}.demo.localhost`                   | Storefront; `/manage` and below is the back office |
| `/api`, `/hubs` and below, on every app host        | The API (`api:8080`)                               |
| `/health/live`, `/health/ready`, on the base domain | The API's health checks                            |

`APP_BASE_DOMAIN` in `.env` sets the base domain (default `demo.localhost`).

Caddy serves the four apps in one of two modes, picked by `APP_SERVING`:

| Mode            | Start                                                                                                     | Caddy serves                                                                                                                                                          |
| --------------- | --------------------------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `dev` (default) | `pnpm dev` from the repo root, with the stack up                                                          | The Vite dev servers on `127.0.0.1:5173`–`5176`, through `host.docker.internal`, with hot reload (`caddy/apps-dev.caddy`)                                             |
| `static`        | `pnpm build`, then `docker compose -f docker-compose.yml -f deploy/docker-compose.static.yml up -d caddy` | Each app's `dist/`, mounted read-only (`caddy/apps-static.caddy`): hashed assets cached for a year, `index.html` revalidated, unknown paths fall back to `index.html` |

The ports are landing 5173, storefront 5174, back office 5175 (served under `/manage/`) and admin 5176. In dev mode an app whose dev server isn't running answers `502`. To go back to dev mode, `docker compose up -d caddy` without the override.

.NET, Node and `.http` clients use Windows name resolution, which doesn't send `*.localhost` here. `deploy\hosts-entries.ps1`, run from an elevated PowerShell, adds the base domain, admin, media and the tenants you pass with `-Tenants` to the hosts file; `-Remove` takes them out.

**Trust the local CA once**, so browsers open the hosts without a warning. With the stack running, from the repo root:

```powershell
powershell -ExecutionPolicy Bypass -File deploy\trust-local-ca.ps1
```

It adds Caddy's root certificate to your Windows user's Trusted Root store; Windows asks you to confirm. `deploy\untrust-local-ca.ps1`, run the same way, removes it. The CA lives in the `caddy-data` volume: run the untrust script before `docker compose down -v`, and the trust script again after the next start. If the container is already gone, list the Caddy roots with `Get-ChildItem Cert:\CurrentUser\Root | Where-Object Subject -like 'CN=Caddy Local Authority*'` and pass the thumbprint as `-Thumbprint`.

**SQL Server edition:** `MSSQL_PID` in `.env` picks it: `Developer` (the default, Enterprise features) or `Express` (what production runs). Change it, then `docker compose up -d --wait sql`. Both editions run with the production caps: `MSSQL_MEMORY_LIMIT_MB=2500` and 2 CPUs. The same migrations run on every edition: an index marked `IsCreatedOnline()` is built online on Developer, Enterprise and Azure SQL, and the plain way on Express ([`EditionAwareMigrationsSqlGenerator`](../apps/api/src/Demo.Data/Migrating/EditionAwareMigrationsSqlGenerator.cs)).

**Stop:** `docker compose down` keeps the database and the uploaded photos; `docker compose down -v` deletes both.
