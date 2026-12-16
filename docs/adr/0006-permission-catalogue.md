# ADR-0006: Permission catalogue in code, roles in the database

- **Status:** Accepted
- **Date:** 2026-12-16
- **References:** D1.3d, D6.4, D8.1, D8.3, R10

## Context

Restaurants need a few sensible roles from day one, and also want their own roles: an auditor, say, or a shift lead. The API is the authority. The back office only hides what the API would refuse anyway. A new feature brings new permissions, and those must not quietly reach roles a tenant wrote by hand.

## Decision

**Permissions are typed constants in a catalogue in code. Roles live in the database.**

- **Keys** follow `area.action`, such as `staff.write` or `stores.hours.write`. Each one has metadata in code: its surface (back office or POS), whether it is sensitive, and which permissions it requires. Reserved POS keys exist in the catalogue but belong to no role yet.
- **System roles** (Owner, Manager, Reports) take their permission sets from code. Owner gets every back-office permission, so a new permission reaches the Owner right away. **Custom roles** store their keys as strings, and the Auditor role starts from a template. A new permission is never added to a custom role automatically, and removed keys are ignored when roles load.
- **Fail closed:** every endpoint declares `RequirePermission(...)`, "any signed-in staff", or anonymous access. An endpoint that declares nothing is refused, and a test that walks every mapped endpoint fails when one is undeclared. A missing permission answers 403 `permission.denied` with the permission's name. Changing tenant-wide data also needs access to every store (`RequireAllStores`), and data in a store outside your scope answers 404.
- **Grant ceiling:** you can only give a role and stores within what you hold yourself.
- **`/api/backoffice/me`** returns the effective permissions and store scope, so the UI can show or hide controls.
- **Evidence:** a generated permission matrix calls every gated endpoint as each seeded role and as a single-store member. CI publishes it with each PR run.

## Options considered

- **Catalogue in code, roles in data (chosen).** Permissions are checked by the compiler, roles stay flexible for each tenant, and system roles can't drift.
- **Fixed roles only.** Simpler, but restaurants can't fit their own staff structure.
- **Everything in the database**, permissions included. Typos become run-time bugs, and new permissions need data migrations.
- **Policy-based authorization with claims in the cookie.** Permissions would go stale until the next sign-in. Loading them per request, with a short cache, keeps changes immediate.

## Trade-offs

- A renamed permission needs a migration that maps the old key in custom roles.
- Permission checks run on every request. A member's access is cached for 30 seconds and cleared when it changes.

## Consequences

- Each new endpoint shows up in the permission matrix automatically.
- Support sessions (M2) add their own fixed set, minus an off-limits list, and a column in the matrix.
- Revisit the granularity if restaurants need finer roles than one permission per area and action.
