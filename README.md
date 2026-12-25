# restaurant-saas-demo

> **Work in progress.** Sign-in, roles, the admin app, menus, stores, opening hours, taxes, the storefront, ordering, payments, refunds, the live order board, the dashboard and sales reports, and the customer list run locally. Going live is next (M6).

A multi-tenant restaurant ordering and back-office SaaS, built as a portfolio demo. Customers order from each restaurant's storefront; staff run orders, menus, stores, roles and reports from a back office; platform staff manage tenants from an admin app.

**Stack:** .NET 10 minimal APIs, EF Core 10, SQL Server 2025, React 19 + Vite + TanStack, pnpm monorepo, Docker Compose with Caddy.

**Built local-first:** the whole system runs on local HTTPS hosts (`demo.localhost`, `{tenant}.demo.localhost`, `admin.demo.localhost`) until it goes live.

**Reports over a million orders:** summary tables answer ten visitors at once in about a tenth of a second or less, where reading the orders takes 15 to 50 seconds or fails. [The benchmarks](docs/benchmarks.md) say how that was measured.

## Run locally

`cp .env.example .env`, set the seven values listed in [deploy/README.md](deploy/README.md#run-locally), then `docker compose up -d --wait`. On Windows, run `powershell -ExecutionPolicy Bypass -File deploy\trust-local-ca.ps1` once so browsers trust the local HTTPS hosts. Details, hosts and ports: [deploy/README.md](deploy/README.md).

## Tracking

- **Milestones M0–M8** and their issues are in this repo's Issues tab.
- Each feature area has a parent issue; each pull request closes one sub-issue.

## Security checks

- **Permission matrix:** every endpoint against each seeded role and a single-store Manager. Permission-gated endpoints are called as each role; the rest are listed by what they declare. When the PR workflow's .NET integration jobs run, one of them shows the matrix in its job summary and attaches it as the `permission-matrix` artifact.
- **Isolation sweep:** every tenant-host endpoint is called with another tenant's IDs and must answer as if they didn't exist ([how a new endpoint joins it](db/README.md)).

## Notes

- All restaurants, brands and people in this project are fictional.
- No real payments are taken: the default is a built-in test provider, and Stripe is only used in test mode, with test keys.
