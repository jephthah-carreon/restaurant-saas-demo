# Architecture diagrams

Each diagram is Mermaid text in a Markdown file, so GitHub draws it and diffs show what changed. Each file gives the decisions it draws, a key to its colours, and an **As built** note that separates what exists in the repo from what later milestones add. The decision rows (D#) come from the project's planning notes, which aren't in this repository yet.

The levels follow the [C4 model](https://c4model.com/): level 1 is the system and the people and services around it, level 2 the containers that run it, level 3 the parts inside one container.

## In the repo

| Diagram                                                           | Shows                                                                                             |
| ----------------------------------------------------------------- | ------------------------------------------------------------------------------------------------- |
| [A1 System context](a1-system-context.md)                         | People, the system and the outside services (C4 level 1)                                          |
| [A2 Containers](a2-containers.md)                                 | Caddy, the four apps, the API, the worker and the databases (C4 level 2)                          |
| [A3 Deployment](a3-deployment.md)                                 | Local Compose, CI, and production from M6                                                         |
| [B1 Project map](b1-project-map.md)                               | The .NET projects and their allowed references (C4 level 3)                                       |
| [B2 Request pipeline](b2-request-pipeline.md)                     | Middleware, the access check and filters, the handler and the save                                |
| [B3 Slice anatomy](b3-slice-anatomy.md)                           | One endpoint's parts, and how jobs and the outbox reach the same data                             |
| [B4 Outside services](b4-outside-services.md)                     | The interfaces in front of outside services, per environment                                      |
| [C1 Data model (ERD)](c1-erd.md)                                  | Every table, generated from the EF Core model and checked by a test                               |
| [C2 Data access path](c2-data-access-path.md)                     | Connection factory, the four logins, the session context and RLS                                  |
| [C3 Migrations](c3-migrations.md)                                 | The EF bundle, the Compose migrate service, the tenant catalog and the edition-aware index builds |
| [C4 Menu tables](c4-menu-tables.md)                               | The shared menu, what each store changes, and how they combine                                    |
| [C5 Order tables](c5-order-tables.md)                             | Orders as they were sold, payments, refunds and deliveries                                        |
| [C6 Reporting pipeline](c6-reporting-pipeline.md)                 | From orders and refunds through views and summaries to the dashboard                              |
| [D1 SPA structure](d1-spa-structure.md)                           | Routes, Query, providers, shared packages and the API client                                      |
| [D2 Request contract](d2-request-contract.md)                     | What an edit sends and how each refusal is answered                                               |
| [D3 Realtime](d3-realtime.md)                                     | From a saved change through the outbox and SignalR to the open pages                              |
| [D4 API client generation](d4-api-client-generation.md)           | OpenAPI documents per route group, generated types, the clients and the CI checks                 |
| [E1 Sign-in](e1-sign-in.md)                                       | Password with an optional second step, passkeys, and the demo handoff                             |
| [E2 Invites and password reset](e2-invites-and-password-reset.md) | Inviting staff, accepting, and resetting a password                                               |
| [E3 Support session](e3-support-session.md)                       | Start, handoff, read-only, allow changes, end, and the Owner notice                               |
| [E4 Checkout and payment](e4-checkout-and-payment.md)             | From the cart to a paid order: quote, order, payment and webhook                                  |
| [E5 Order lifecycle](e5-order-lifecycle.md)                       | The states of an order and of its payment, and who moves them                                     |
| [E6 Refunds](e6-refunds.md)                                       | Recording, sending and settling a refund                                                          |

## How diagrams get here

Diagrams are drafted and reviewed on a working board. Once a diagram is agreed and its milestone is built, it moves here, and from then on the file here is the source of truth. Later diagrams are drawn at the start of the milestone that needs them. The data model is the exception to editing by hand: [C1](c1-erd.md) is generated from the EF Core model, and a unit test fails when the two differ.

When a decision, an ADR or the code changes what a diagram shows, the file here and its board frame are updated in the same change.
