# ADR-0011: Test stack and quality gates

- **Status:** Accepted
- **Date:** 2026-12-16
- **References:** D17.1, D17.2, D6.1, D8.3, D5.3

## Context

The riskiest parts of this product are the ones a mock can't show: tenant isolation in the database, row-level security under each login, permissions across roles, time zones and clock changes, and money. One developer builds it, so the tests have to catch regressions without a reviewer. They also have to run the same way locally, in CI and in a cloud container.

## Decision

**Tests run against a real SQL Server and the real HTTP pipeline. Mocks are kept for outside services.**

- **.NET:**
  - xUnit v3 on Microsoft Testing Platform, with Shouldly assertions.
  - `WebApplicationFactory` for API tests, and one SQL Server container per run (Testcontainers), reset with Respawn before each test that needs a clean database.
  - Tests connect through the same four database logins the app uses, so row-level security is exercised.
  - `FakeTimeProvider` covers lifetimes and expiry. Daylight-saving cases for the US and AU stores join with trading-day code (M3).
  - ArchUnitNET architecture tests enforce module references, banned `IgnoreQueryFilters`, bulk writes outside the audit wrapper and catalogued problem codes. An integration test checks that every mapped endpoint declares its access.
- **Named suites for key decisions:**
  - the isolation sweep, also run as a single-store member ([ADR-0004](0004-tenancy-and-row-level-security.md)),
  - row-level security coverage and pooled-connection leaks,
  - the generated permission matrix, published by CI ([ADR-0006](0006-permission-catalogue.md)),
  - audit fail-closed behaviour and the hash-chain verifier ([ADR-0012](0012-audit-hash-chain.md)),
  - the error-code catalogue.
- **Web:** Vitest and Testing Library for the apps' components, Node's own test runner for the API client, and Playwright end-to-end tests against the full Compose stack behind Caddy, at desktop size and 360 px.
- **Gates on each PR, for the areas it changes:** format, lint, type checks, `pnpm audit`, the committed OpenAPI documents and API client being current, then unit, integration, architecture and end-to-end tests. Test method names may use underscores; CA1707 is off for test projects only.
- **Decided, arriving with the code they guard:**
  - property-based money tests with CsCheck (M3),
  - Stryker.NET mutation testing on money, pricing and permissions, nightly and reported, not gating at first,
  - Stripe contract tests in test mode, nightly (M4),
  - published coverage and test reports.

## Options considered

- **Real database and real pipeline (chosen).** Slower than in-memory tests, but it catches what matters here: RLS, filters, concurrency tokens and the middleware order.
- **EF Core's in-memory or SQLite provider.** Fast, but no row-level security, no `SESSION_CONTEXT`, and different SQL. Isolation tests would pass for the wrong reasons.
- **Mock-heavy unit tests of handlers.** They test the mocks. Handlers are concrete classes tested against the database ([ADR-0003](0003-concrete-handlers.md)), and fakes are for outside vendors only ([ADR-0017](0017-vendors-behind-capability-interfaces.md)).
- **FluentAssertions.** Its licence changed to commercial for new versions. Shouldly is MIT and reads just as well.

## Trade-offs

- An integration run takes minutes, not seconds. One container per run and Respawn keep it bearable.
- Docker is required to run the tests, locally and in CI.

## Consequences

- Each new endpoint is covered by the isolation sweep and the permission matrix without new test code. An endpoint that can't be covered fails until it says why.
- Mutation testing will show where coverage numbers flatter the tests. Revisit gating once the score is stable.
