# ADR-0009: Background jobs in the API host

- **Status:** Superseded by [ADR-0020](0020-jobs-in-a-worker.md)
- **Date:** 2026-12-06 (records the first-draft decision, replaced before any code was written)
- **References:** D3.2

## Context

The demo needs scheduled background work: refreshing report summaries, resetting the public demo, cleaning up visitor tenants and expired sessions. The first architecture draft aimed for the fewest deployables and the lowest cost.

## Decision

Run the jobs as hosted services inside the API process, and move them to Azure Functions later if needed.

## Options considered

- **Hosted services in the API (chosen in the draft).** One deployable, nothing extra to run or pay for.
- **Azure Functions with timer triggers.** Documented as the later move; tied to Azure and to its run-time limits.

## Trade-offs

- Heavy jobs share CPU and memory with requests.
- A deploy restarts the API and kills any job that is running, such as a demo reset halfway through.
- When the API scales out to more than one instance, every instance runs every job unless something extra stops it.

## Consequences

These trade-offs outweighed the saving of one deployable: heavy jobs would slow requests, a deploy could stop a demo reset halfway, and scaling out the API would run every job more than once. The decision was replaced before any job code was written, by [ADR-0020](0020-jobs-in-a-worker.md): plain job classes run by a separate worker container, each job holding a database lock.
