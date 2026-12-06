# Agent checks

How a change is checked against the running stack before its PR asks for review. Unit and integration tests run in CI; these checks cover what only the whole stack shows: Caddy routing, real hosts, the browser.

## Start the stack

From the repo root, on the Windows laptop:

1. `cp .env.example .env` and set `MSSQL_SA_PASSWORD`.
2. `docker compose up -d --wait`: returns once SQL Server and the API pass their healthchecks and Caddy has started.
3. Trust the local CA once: `powershell -ExecutionPolicy Bypass -File deploy\trust-local-ca.ps1`.
4. `pnpm dev` in a second terminal (it keeps running): the four apps' dev servers, which Caddy serves on the hosts below. To check the production build instead, see the static mode in `deploy/README.md`.
5. For `.http` clients, .NET and Node, which don't resolve `*.localhost` themselves, add the hosts from an elevated PowerShell: `powershell -ExecutionPolicy Bypass -File deploy\hosts-entries.ps1 -Tenants demo-tenant`. Pass every tenant slug the check uses, comma-separated (`-Tenants demo-tenant,second-tenant`); `-Remove` takes the entries out.

`deploy/README.md` has the services, ports and troubleshooting.

## Hosts

| Host                              | Serves                                                  |
| --------------------------------- | ------------------------------------------------------- |
| `https://demo.localhost`          | Landing; `/health/live` and `/health/ready` are the API |
| `https://admin.demo.localhost`    | Admin                                                   |
| `https://{tenant}.demo.localhost` | Storefront; `/manage` and below is the back office      |
| `/api` and `/hubs`, on every host | The API                                                 |

Personas (a signed-in owner, staff member, customer or platform admin) arrive with #46 as `/demo/start?persona=…`. Until then, checks run anonymous.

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

Tests live in `e2e/tests/<area>/<feature>.spec.ts` and run against the stack above, in the `desktop` and `mobile-360` projects. Persona fixtures arrive with #46.

Local runs use the Chrome installed on this machine, so there is nothing to download; only CI installs Playwright's Chromium. From the repo root:

```bash
pnpm e2e
```

`APP_BASE_DOMAIN` changes the hosts. Playwright reads it from the shell, not from `.env`, so export the value Caddy gets from `.env` before `pnpm e2e`. With Caddy in static mode, run `APP_SERVING=static pnpm e2e` to include `tests/serving/`. A failed test keeps its trace and screenshot in `e2e/test-results/`; `e2e/playwright-report/` has the HTML report. Both are gitignored.

## Evidence

The PR's Screenshots section holds a screenshot per persona and width the change touches, and says which checks ran. Report a check that couldn't run as not run, with the reason.
