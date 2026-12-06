# ADR-0010: A generated TypeScript client: openapi-typescript and openapi-fetch

- **Status:** Accepted
- **Date:** 2026-12-06
- **References:** D14.1

## Context

Four React apps call the API ([ADR-0002](0002-deployables.md)). If request and response types are written by hand, they drift from the API, and the mistake shows up at run time in the browser. The API already describes itself: .NET 10's built-in OpenAPI support writes three documents at build time (storefront, backoffice, platform) into `apps/api/openapi/`.

## Decision

`packages/api-client` generates its types from those documents and wraps them in a typed fetch client:

- **openapi-typescript** turns each document into a `paths` type (`src/generated/<name>.ts`). The generated files are committed.
- **openapi-fetch** gives a small client per document: `createStorefrontClient()`, `createBackofficeClient()`, `createPlatformClient()`. Paths carry their full `/api/...` prefix, so the base URL defaults to the page's origin.
- **TanStack Query** options and query-key factories are written by hand per feature, on top of the client.

Two checks keep the chain current. The .NET CI job fails if the built OpenAPI documents differ from the committed ones; the web job runs `pnpm api-client:check`, which regenerates in memory and fails if the committed client differs. An API change therefore can't merge without both the new documents and the new client.

## Options considered

- **openapi-typescript + openapi-fetch (chosen).** Types only plus a client of a few kilobytes; no generated classes; the path and method strings are checked by the compiler.
- **A full client generator (OpenAPI Generator, NSwag, Kiota).** Generates classes and methods per operation. Heavier bundles, more generated code to review, and a separate runtime per generator.
- **Orval or a similar generator of Query hooks.** Saves hand-written hooks, but ties the generated code to one data library and hides the query keys the apps need to invalidate after realtime updates.
- **Hand-written fetch calls and types.** No tooling, but nothing stops the types drifting from the API.

## Trade-offs

- Query options and keys are written by hand. That's more code per feature, kept on purpose: cache keys and invalidation are app decisions.
- The client is only as accurate as the OpenAPI documents. Endpoint metadata (response types, and the standard error body each endpoint can return) has to be complete, or the types are too loose.
- Generated files sit in the repository and show up in diffs; the check makes sure they are never edited by hand.

## Consequences

- A breaking API change fails the type check in every app that uses it, in the same pull request.
- The generated client has no paths until the first endpoints land in M1.
- Moving to another client library later means replacing one package and the calls in each feature's query options, which is where the calls live.
