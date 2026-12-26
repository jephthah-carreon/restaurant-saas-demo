# e2e

Playwright tests that run against the whole local stack, through Caddy on the real app hosts. `docs/agent-checks.md` covers starting the stack, the browser install and when to run them.

- `playwright.config.ts`: the `desktop` and `mobile-360` projects.
- `support/hosts.ts`: the landing, admin and tenant URLs, from `APP_BASE_DOMAIN` and, for a second stack, `APP_HTTPS_PORT`.
- `support/console.ts`: collects console errors, page errors and failed responses, so a spec can assert there were none.
- `support/favicon.ts`: fetches the page's icon link and expects an SVG, not the SPA fallback.
- `support/ordering.ts`, `support/own-restaurant.ts`, `support/personas.ts`: put an order through, make a restaurant of the spec's own, and sign in as a demo persona.
- `support/sent-cookies.ts`: Chrome's own record of the cookies and `Sec-Fetch-Site` each request went out with.
- `fixtures/open-store.sql`: keeps the stores that the specs order from open, and gives Sydney a surcharge today; `docs/agent-checks.md` has the command.
- `fixtures/smoke-tenants.sql`: the two tenants `tests/security/` needs; `docs/agent-checks.md` has the command.
- `tests/<area>/<feature>.spec.ts`: one file per feature; `tests/smoke/` opens each app's home page, `tests/serving/` checks what Caddy serves (images and headers in both modes, cache headers and the fallback only with `APP_SERVING=static`), `tests/security/` checks that tenant hosts keep their cookies and refuse each other's writes, `tests/admin/`, `tests/backoffice/` and `tests/storefront/` cover each app's features, `tests/demo/` the persona handoff and `tests/tour/` what crosses the apps: a support session, and an order from the menu to the refund.

CI builds the apps, starts the stack with Caddy in static mode (`deploy/docker-compose.static.yml`), seeds the smoke tenants, makes the performance restaurant with 3,000 orders and runs the suite.
