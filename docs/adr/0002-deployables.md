# ADR-0002: Deployables: one API with route groups, a worker, four static apps

- **Status:** Accepted
- **Date:** 2026-12-06
- **References:** D1.2a, D1.2b, D3.1, D3.2, D4.2, D9.5, D20.1

## Context

The product has four audiences: guests ordering from a restaurant's storefront, restaurant staff in the back office, platform admins, and visitors to the marketing site. Each needs its own screens and its own security rules. Background work (summary refreshes, demo resets, clean-ups) shouldn't slow down requests. The demo runs on one small server ([ADR-0016](0016-hosting.md)), so every extra deployable costs memory and operations work.

## Decision

Three kinds of deployable, run together by Docker Compose:

1. **One API** (`Demo.Api`) with five route groups:

   | Group      | Path                          | Used by                                                                     |
   | ---------- | ----------------------------- | --------------------------------------------------------------------------- |
   | Storefront | `/api/storefront/{storeSlug}` | Guests (no customer sign-in in v1)                                          |
   | Backoffice | `/api/backoffice`             | Restaurant staff                                                            |
   | Auth       | `/api/auth`                   | Every app that signs users in                                               |
   | Platform   | `/api/platform`               | Platform admins; the only group that turns the tenant filter off on purpose |
   | Webhooks   | `/api/webhooks`               | Outside services (payments, email), not in any OpenAPI document             |

   Storefront, backoffice and platform each get their own OpenAPI document; auth endpoints appear in all three. A few endpoints serve every host and sit outside the groups: the health checks and `/api/client-errors`, where the apps report uncaught errors.

2. **One worker** (`Demo.Worker`): a .NET worker container that runs the scheduled jobs. Why the jobs left the API is recorded in [ADR-0020](0020-jobs-in-a-worker.md).

3. **Four static frontend apps**, each a Vite build served by Caddy from its own folder (during development Caddy can instead proxy to the Vite dev servers, on the same hosts):

   | App               | Host                       |
   | ----------------- | -------------------------- |
   | `apps/storefront` | `{tenant}.<domain>/`       |
   | `apps/backoffice` | `{tenant}.<domain>/manage` |
   | `apps/admin`      | `admin.<domain>`           |
   | `apps/landing`    | `<domain>`                 |

   Shared frontend code lives in `packages/ui`, `packages/api-client` and `packages/config`.

## Options considered

- **One API with route groups (chosen).** One process, one deploy, one set of cross-cutting code (tenancy, auth, error responses). Groups keep the boundaries visible, so a group can become its own service later.
- **A backend-for-frontend per app.** Four APIs to deploy and keep in step, mostly duplicating each other. Worth it only when apps need very different data shapes or are owned by different teams.
- **Microservices by business area.** Network calls, distributed data and several deploys for a product one developer builds. Too much for this size.
- **One frontend app with role-based sections.** Every guest would download back-office and admin code, and one Content Security Policy would have to allow everything (only the storefront loads the payment script).

## Trade-offs

- A heavy request in one group shares CPU with the others. Moving jobs to the worker keeps the heaviest work out; rate limits cover the rest (on sign-in from M1, on the whole API before go-live).
- Four frontend builds mean four configs to keep in step; the shared Vite preset in `packages/config` carries that.
- The platform group sits in the same process as tenant code. It is the one place the tenant filter is off, so it needs its own authorization policy and tests (built with identity in M1).

## Consequences

- Each app gets the smallest bundle and the tightest Content Security Policy for its audience.
- The API scales as one unit; when it scales out, the jobs don't run twice, because they live in the worker and take a database lock ([ADR-0020](0020-jobs-in-a-worker.md)).
- A route group can be split into its own service if load or ownership demands it, without changing its URLs.
