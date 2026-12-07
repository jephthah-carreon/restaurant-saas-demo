# deploy

Caddyfile, Docker Compose overrides and infrastructure-as-code for hosting. The local stack itself is `docker-compose.yml` at the repo root.

## Run locally

**Prerequisites:** Docker Desktop on WSL 2 (or Docker Engine on Linux).

1. `cp .env.example .env` and set `MSSQL_SA_PASSWORD`.
2. `docker compose up -d --wait`

| Service          | From this machine            | From other containers                                   |
| ---------------- | ---------------------------- | ------------------------------------------------------- |
| SQL Server 2025  | `127.0.0.1,1433` (user `sa`) | `sql:1433`                                              |
| Mailpit          | http://127.0.0.1:8025        | SMTP `mailpit:1025`                                     |
| Aspire dashboard | http://127.0.0.1:18888       | OTLP `dashboard:18889` (gRPC), `dashboard:18890` (HTTP) |

Every port is published on `127.0.0.1` only, so nothing is reachable from the network. Mailpit and the dashboard have no sign-in, so each also accepts only its own host names (`MP_ALLOWED_HOSTS`, `AllowedHosts`): a web page that points another name at 127.0.0.1 (DNS rebinding) gets 403 or 400.

**SA password:** SQL Server sets it only when the `sql-data` volume is first created; changing `.env` afterwards doesn't change it, and the healthcheck then fails. To change it, run `ALTER LOGIN sa WITH PASSWORD = '…'` while the stack is up and then update `.env`, or delete the volume with `docker compose down -v` (this deletes the data).

**SQL Server edition:** `MSSQL_PID` in `.env` picks it: `Developer` (the default, Enterprise features) or `Express` (what production runs). Change it, then `docker compose up -d --wait sql`. Both editions run with the production caps: `MSSQL_MEMORY_LIMIT_MB=2500` and 2 CPUs.

**Stop:** `docker compose down` keeps the database volume; `docker compose down -v` deletes it.
