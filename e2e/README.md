# e2e

Playwright tests that run against the whole local stack, through Caddy on the real app hosts. `docs/agent-checks.md` covers starting the stack, the browser install and when to run them.

- `playwright.config.ts`: the `desktop` and `mobile-360` projects.
- `support/hosts.ts`: the landing, admin and tenant URLs, from `APP_BASE_DOMAIN`.
- `support/console.ts`: collects console errors, page errors and failed responses, so a spec can assert there were none.
- `support/favicon.ts`: fetches the page's icon link and expects an SVG, not the SPA fallback.
- `tests/<area>/<feature>.spec.ts`: one file per feature; `tests/smoke/` opens each app's home page, and `tests/serving/` checks static mode's cache headers and fallback (it runs only with `APP_SERVING=static`).

CI builds the apps and runs the suite against Caddy in static mode (`deploy/docker-compose.static.yml`), with only Caddy started.
