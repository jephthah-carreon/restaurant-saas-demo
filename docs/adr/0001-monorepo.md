# ADR-0001: One monorepo with pnpm workspaces and one .NET solution

- **Status:** Accepted
- **Date:** 2026-12-06
- **References:** D4.1, D22.1

## Context

The demo has a .NET API and worker, four React apps, shared frontend packages, end-to-end tests and deployment files. One developer builds it, and reviewers need to see how the parts fit. Most changes cross the API and the frontend at once: a new endpoint changes the OpenAPI document, the generated client and the screen that calls it.

## Decision

Everything lives in one public repository. The frontend side is a **pnpm workspace** (`apps/*`, `packages/*`, `e2e`); the backend side is **one .NET solution** (`Demo.slnx`) for every project under `apps/api`. One pull-request workflow checks both sides, and a path filter runs only the jobs a change touches.

Shared build settings live once, at the root:

- `Directory.Packages.props`: Central Package Management, so every .NET project uses the same package versions.
- `Directory.Build.props`: nullable on, warnings as errors, code style enforced in the build. `Directory.Build.targets` adds the test packages to every test project.
- `packages/config`: the shared TypeScript, ESLint, Vite and Tailwind settings the apps extend.

## Options considered

- **Monorepo (chosen).** One clone, one CI, atomic API-and-UI changes, one place to review.
- **Polyrepo: one repository per app or service.** Each part versions and deploys on its own, and access can differ per repository. It needs a published package or a copied client for every shared piece, and a change across the API and a frontend becomes several linked pull requests.

## Trade-offs

- CI must be selective, or every change runs every job. The path filter (`.github/scripts/changed-areas.sh`) and its tests carry that cost.
- Two package managers (pnpm and NuGet) sit side by side, each with its own update routine.
- Anyone with write access can change any part. That's fine for one developer and a public demo.

## Consequences

- A contract change lands in one commit: the API, the regenerated client ([ADR-0010](0010-generated-api-client.md)) and the screen that uses it.
- Shared code is used directly (`workspace:*`, project references), with nothing to publish.
- Architecture tests and an ESLint boundaries rule keep the shared layers from depending on app code, which a monorepo would otherwise make easy.
- **A polyrepo becomes the right call** when separate teams or vendors own parts, when parts release on different cycles (for example, point-of-sale or kiosk apps shipped through app stores), or when access must differ per part. A folder can then be split out with its history using `git filter-repo`.
