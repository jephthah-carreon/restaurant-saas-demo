# ADR-0003: Vertical slices with concrete handlers; no mediator library

- **Status:** Accepted
- **Date:** 2026-12-16
- **References:** D5.1, D5.5, D5.8, R7

## Context

Every endpoint needs the same HTTP concerns: input validation, a declared permission, the tenant on the host matching the session, CSRF checks, and rate limits. It also needs the same safety rules: tenant isolation and audit. .NET projects usually take one of two shapes. In the first, each endpoint calls its own handler. In the second, every request goes through a generic dispatcher (a "mediator") whose pipeline adds the cross-cutting behaviour. Both are mainstream, and Microsoft's own samples use both. The person building this works alone, so every extra layer has to earn its place.

## Decision

Each feature is a vertical slice: its endpoints, handlers and request and response types live together. **An endpoint calls its own concrete handler.** Nothing dispatches by message type, and there is no mediator library.

- **HTTP concerns are filters and middleware** on route groups and endpoints: `RequirePermission`, `RequireAllStores`, validation, CSRF and rate limits.
- **Expected failures are typed results** (`Results<Ok<T>, NotFound, ProblemHttpResult>`) mapped to catalogued problem codes. No exceptions are thrown for outcomes a caller can expect.
- **Safety doesn't depend on HTTP.** Tenant isolation lives in EF Core query filters and row-level security ([ADR-0004](0004-tenancy-and-row-level-security.md)), and audit lives in the save interceptor ([ADR-0012](0012-audit-hash-chain.md)). A job or a webhook calling the same code gets the same protection.
- **As built in M1:** a handler is a static method in its slice's endpoint class (for example `AuthEndpoints.SignInAsync`), with its services injected as parameters. A handler moves to its own class in `Demo.Features` once a caller outside HTTP needs it, such as a worker job or a webhook. That caller gets a small wrapper that sets the tenant and audit context first.

## Options considered

- **Concrete handlers with endpoint filters (chosen).** This is framework-native and matches the current ASP.NET Core docs. "Go to definition" lands on the code that runs, and the OpenAPI metadata sits next to the endpoint.
- **Generic handlers behind a mediator pipeline** (`ICommandHandler<,>`, or the source-generated `Mediator` package). Cross-cutting behaviour is written once as pipeline steps, and it suits large teams with many request types. Here it adds a layer of indirection, and it duplicates what endpoint filters already do. MediatR's licence change since 2025 is a further cost.
- **Controllers.** They work, but minimal APIs are the direction of the platform. Filters and typed results give the same structure with less ceremony.

## Trade-offs

- A cross-cutting rule has to be attached to each route group or endpoint, rather than living in one pipeline. Tests make up for that: an integration test requires every endpoint to declare its access, and architecture tests require problem responses to go through the catalogue and bulk writes through the audit wrapper.
- Static handler methods can't be swapped out in tests. That is intended: handlers are tested against a real database, not mocked.

## Consequences

- New endpoints follow one visible pattern, and the permission matrix and isolation sweep discover them on their own.
- **When to switch to a mediator:** when more than a handful of non-HTTP callers need the same cross-cutting steps, or when a team grows past one person and wants behaviour enforced in one place. The switch is mechanical: each handler becomes a `Handle` method behind an interface, and the filters become pipeline steps.
