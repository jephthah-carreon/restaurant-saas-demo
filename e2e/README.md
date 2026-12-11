# e2e

Playwright tests that run against the whole local stack, through Caddy on the real app hosts. `docs/agent-checks.md` covers starting the stack, the browser install and when to run them.

- `playwright.config.ts`: the `desktop` and `mobile-360` projects.
- `support/hosts.ts`: the landing, admin and tenant URLs, from `APP_BASE_DOMAIN` and, for a second stack, `APP_HTTPS_PORT`.
- `support/console.ts`: collects console errors, page errors and failed responses, so a spec can assert there were none.
- `support/favicon.ts`: fetches the page's icon link and expects an SVG, not the SPA fallback.
- `support/sent-cookies.ts`: Chrome's own record of the cookies and `Sec-Fetch-Site` each request went out with.
- `fixtures/smoke-tenants.sql`: the two tenants `tests/security/` needs; `docs/agent-checks.md` has the command.
- `tests/<area>/<feature>.spec.ts`: one file per feature; `tests/smoke/` opens each app's home page, `tests/serving/` checks static mode's cache headers and fallback (it runs only with `APP_SERVING=static`), and `tests/security/` checks that tenant hosts keep their cookies and refuse each other's writes.

CI builds the apps, starts the stack with Caddy in static mode (`deploy/docker-compose.static.yml`), seeds the smoke tenants and runs the suite.
