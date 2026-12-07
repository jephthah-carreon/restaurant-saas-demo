# deploy

Caddyfile, Docker Compose overrides and infrastructure-as-code for hosting. The local stack itself is `docker-compose.yml` at the repo root.

## Run locally

**Prerequisites:** Docker Desktop on WSL 2 (or Docker Engine on Linux; the CA trust step below is Windows-only).

1. `cp .env.example .env` and set `MSSQL_SA_PASSWORD`.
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

The API reports healthy once `/health/live` answers (`dotnet Demo.Api.dll --probe`, since the image has no shell or curl); Caddy starts after that. The worker has no healthcheck: its log shows a heartbeat each interval.

The API and the worker send traces, metrics and logs to the Aspire dashboard over OTLP. Caddy and the API share the `edge` network (`EDGE_SUBNET` in `.env`, default `172.29.10.0/24`); the API trusts `X-Forwarded-For` and `X-Forwarded-Proto` from that subnet only.

## App hosts over HTTPS

Caddy serves every app host on `127.0.0.1:443` with a certificate from its own local CA (`caddy/Caddyfile`). `*.localhost` names point at this machine in browsers and curl, so no hosts file entry is needed. Windows curl needs `--ssl-no-revoke`: the local certificates have no revocation endpoint to check.

| Host                                                | Serves                                             |
| --------------------------------------------------- | -------------------------------------------------- |
| `https://demo.localhost`                            | Landing                                            |
| `https://admin.demo.localhost`                      | Admin                                              |
| `https://{tenant}.demo.localhost`                   | Storefront; `/manage` and below is the back office |
| `/api`, `/hubs` and below, on every host            | The API (`api:8080`)                               |
| `/health/live`, `/health/ready`, on the base domain | The API's health checks                            |

Each app host serves a placeholder until the apps arrive (`caddy/apps-placeholder.caddy`). `APP_BASE_DOMAIN` in `.env` sets the base domain (default `demo.localhost`).

.NET, Node and `.http` clients use Windows name resolution, which doesn't send `*.localhost` here. `deploy\hosts-entries.ps1`, run from an elevated PowerShell, adds the base domain, admin and the tenants you pass with `-Tenants` to the hosts file; `-Remove` takes them out.

**Trust the local CA once**, so browsers open the hosts without a warning. With the stack running, from the repo root:

```powershell
powershell -ExecutionPolicy Bypass -File deploy\trust-local-ca.ps1
```

It adds Caddy's root certificate to your Windows user's Trusted Root store; Windows asks you to confirm. `deploy\untrust-local-ca.ps1`, run the same way, removes it. The CA lives in the `caddy-data` volume: run the untrust script before `docker compose down -v`, and the trust script again after the next start. If the container is already gone, list the Caddy roots with `Get-ChildItem Cert:\CurrentUser\Root | Where-Object Subject -like 'CN=Caddy Local Authority*'` and pass the thumbprint as `-Thumbprint`.

**SQL Server edition:** `MSSQL_PID` in `.env` picks it: `Developer` (the default, Enterprise features) or `Express` (what production runs). Change it, then `docker compose up -d --wait sql`. Both editions run with the production caps: `MSSQL_MEMORY_LIMIT_MB=2500` and 2 CPUs.

**Stop:** `docker compose down` keeps the database volume; `docker compose down -v` deletes it.
