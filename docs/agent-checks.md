# Agent checks

How a change is checked against the running stack before its PR asks for review. Unit and integration tests run in CI; these checks cover what only the whole stack shows: Caddy routing, real hosts, the browser.

## Start the stack

From the repo root, on the Windows laptop:

1. `cp .env.example .env` and set the values listed in [`deploy/README.md`](../deploy/README.md#run-locally).
2. `docker compose up -d --wait`: returns once SQL Server and the API pass their healthchecks and Caddy has started. The performance page and its Playwright spec also need Big Data Bistro: `docker compose --profile performance up -d`, with `PERFORMANCE_ORDERS=3000` in `.env` for one that is made in a minute.
3. Trust the local CA once: `powershell -ExecutionPolicy Bypass -File deploy\trust-local-ca.ps1`.
4. `pnpm dev` in a second terminal (it keeps running): the four apps' dev servers, which Caddy serves on the hosts below. To check the production build instead, see the static mode in `deploy/README.md`.
5. For `.http` clients, .NET and Node, which don't resolve `*.localhost` themselves, add the hosts from an elevated PowerShell: `powershell -ExecutionPolicy Bypass -File deploy\hosts-entries.ps1 -Tenants demo-tenant`. Pass every tenant slug the check uses, comma-separated (`-Tenants demo-tenant,second-tenant`); `-Remove` takes the entries out.

`deploy/README.md` has the services, ports and troubleshooting.

## Hosts

| Host                                  | Serves                                                  |
| ------------------------------------- | ------------------------------------------------------- |
| `https://demo.localhost`              | Landing; `/health/live` and `/health/ready` are the API |
| `https://admin.demo.localhost`        | Admin                                                   |
| `https://media.demo.localhost`        | Uploaded photos and preset images                       |
| `https://{tenant}.demo.localhost`     | Storefront; `/manage` and below is the back office      |
| `/api` and `/hubs`, on every app host | The API                                                 |

`/demo/start?persona=…` signs in as a persona: a restaurant's owner, manager or other staff on its tenant host, or a platform admin on the admin host.

## API checks

Each feature folder under `apps/api/src` keeps a `.http` file next to its endpoints, run from Visual Studio, Rider or the VS Code REST Client against the hosts above. The first is `apps/api/src/Demo.Api/Health/health.http`.

For an endpoint, cover:

- success, with the response body and status;
- invalid input: `400` problem details naming the field;
- no session: `401`;
- wrong role: `403`;
- another tenant's resource: `404`, never its data;
- `ETag` and `If-Match` where the endpoint takes them: `412` on a stale tag.

Every error is `application/problem+json` with a `traceId` that matches the request's `traceparent` and the trace in the Aspire dashboard (http://127.0.0.1:18888).

## UI checks

With Claude in Chrome, open each persona the change affects, at desktop width and at 360 px. Check that:

- the flow completes and reads correctly;
- the console has no errors or warnings;
- the network panel has no failed requests and no `4xx` or `5xx` the flow doesn't expect.

## Playwright

Tests live in `e2e/tests/<area>/<feature>.spec.ts` and run against the stack above, in the `desktop` and `mobile-360` projects. `support/personas.ts` signs a test in as a persona.

Local runs use the Chrome installed on this machine, so there is nothing to download; only CI installs Playwright's Chromium. From the repo root:

```bash
pnpm e2e
```

`APP_BASE_DOMAIN` changes the hosts. Playwright reads it from the shell, not from `.env`, so export the value Caddy gets from `.env` before `pnpm e2e`. With Caddy in static mode, run `APP_SERVING=static pnpm e2e` to include `tests/serving/`. A failed test keeps its trace and screenshot in `e2e/test-results/`; `e2e/playwright-report/` has the HTML report. Both are gitignored.

For a second stack beside this one (another Compose project with Caddy on another port), set `APP_HTTPS_PORT` to its port, and `E2E_IGNORE_HTTPS_ERRORS=1`: its Caddy has its own root, which Chrome doesn't trust. The API's own links have no port, so on such a stack photos and the admin app's step into a restaurant still go to port 443.

### Host, cookie and CSRF smoke

`tests/security/cross-host.spec.ts` checks, in Chrome, that a cookie one tenant host sets is never sent to another, and that a POST from a sibling tenant host is refused even though the browser sends the first host's cookies with it (all tenant hosts are the same site, so SameSite doesn't stop it; D5.7). It runs against two tenants, `smoke-a` and `smoke-b`. Add them once per database, from the repo root in bash (Git Bash on Windows; it reads the `sa` password from `.env`, quoted or not, and adds only what is missing):

```bash
SQLCMDPASSWORD="$(sed -n 's/^MSSQL_SA_PASSWORD=//p' .env | tr -d '\r' | sed -E "s/^(['\"])(.*)\1\$/\2/")" MSYS_NO_PATHCONV=1 docker compose exec -T -e SQLCMDPASSWORD sql \
  /opt/mssql-tools18/bin/sqlcmd -C -I -S localhost -U sa -d Demo -b -v APP_BASE_DOMAIN="${APP_BASE_DOMAIN:-demo.localhost}" \
  -i /dev/stdin < e2e/fixtures/smoke-tenants.sql
```

`MSYS_NO_PATHCONV=1` stops Git Bash on Windows from rewriting the container paths; other shells ignore it. It prints the smoke tenants' host names, which must match the base domain the tests use. The API remembers an unknown host for 30 seconds, so a run straight after seeding can still get 404: wait, or restart `api`.

### Stores that are always open

The specs that place orders use Harbor Grill's two stores and Sunrise Noodle Bar Sydney, whose seeded hours leave them closed at night. Keep them open with the command above and `e2e/fixtures/open-store.sql` as its file. It also gives Sydney a holiday surcharge for the next seven days, so run it again on an older database. It replaces those stores' settings, so use it only on a stack for tests.

## Evidence

The PR's Screenshots section holds a screenshot per persona and width the change touches, and says which checks ran. Report a check that couldn't run as not run, with the reason.
