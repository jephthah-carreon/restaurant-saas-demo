# e2e

Playwright tests that run against the whole local stack, through Caddy on the real app hosts. `docs/agent-checks.md` covers starting the stack, the browser install and when to run them.

- `playwright.config.ts`: the `desktop` and `mobile-360` projects.
- `support/hosts.ts`: the landing, admin and tenant URLs, from `APP_BASE_DOMAIN`.
- `tests/<area>/<feature>.spec.ts`: one file per feature.
