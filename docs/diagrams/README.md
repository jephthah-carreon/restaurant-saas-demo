# Architecture diagrams

Each diagram is Mermaid text in a Markdown file, so GitHub draws it and diffs show what changed. Each file gives the decisions it draws, a key to its colours, and an **As built** note that separates what exists in the repo from what later milestones add. The decision rows (D#) come from the project's planning notes, which aren't in this repository yet.

The levels follow the [C4 model](https://c4model.com/): level 1 is the system and the people and services around it, level 2 the containers that run it, level 3 the parts inside one container.

## In the repo

| Diagram                                   | Shows                                                                    |
| ----------------------------------------- | ------------------------------------------------------------------------ |
| [A1 System context](a1-system-context.md) | People, the system and the outside services (C4 level 1)                 |
| [A2 Containers](a2-containers.md)         | Caddy, the four apps, the API, the worker and the databases (C4 level 2) |
| [A3 Deployment](a3-deployment.md)         | Local Compose, CI, and production from M6                                |
| [B1 Project map](b1-project-map.md)       | The .NET projects and their allowed references (C4 level 3)              |
| [D1 SPA structure](d1-spa-structure.md)   | Routes, Query, providers, shared packages and the API client             |

## How diagrams get here

Diagrams are drafted and reviewed on a working board. Once a diagram is agreed and its milestone is built, it moves here, and from then on the file here is the source of truth. The other agreed diagrams (request pipeline, slice anatomy, outside-service interfaces, data model, data access path, request contract, sign-in, invites and password reset) move here at M1, once the features they describe are built. Later diagrams are drawn at the start of the milestone that needs them.

When a decision, an ADR or the code changes what a diagram shows, the file here and its board frame are updated in the same change.
