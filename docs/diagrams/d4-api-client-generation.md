# D4 API client generation

How the apps get a typed client for the API. The API describes each route group in its own OpenAPI document, written to the repository on every build. A script turns each document into TypeScript types, and each app calls the API through a small `openapi-fetch` client built on those types. CI fails when either the documents or the generated types are out of date.

**Decisions:** ADR-0010, D2.2
**Key:** blue = our code · yellow = committed generated files · grey = CI · solid arrow = generates or uses · dashed arrow = checked by CI

```mermaid
flowchart LR
    subgraph Api["Demo.Api"]
        Endpoints["Minimal API endpoints<br/>grouped: storefront, backoffice,<br/>platform and auth"]
        Docs["ApiDocuments<br/>AddOpenApi per group, the auth<br/>routes in each, error codes added"]
        Endpoints --> Docs
    end

    subgraph Repo["Committed files"]
        Json["apps/api/openapi/<br/>openapi_storefront.json<br/>openapi_backoffice.json<br/>openapi_platform.json"]
        Types["packages/api-client/src/generated/<br/>storefront.ts, backoffice.ts, platform.ts"]
    end

    Docs -->|"dotnet build<br/>(build-time document generation)"| Json
    Json -->|"pnpm api-client:generate<br/>(openapi-typescript)"| Types

    subgraph Client["packages/api-client"]
        Wrappers["createStorefrontClient, createBackofficeClient,<br/>createPlatformClient (openapi-fetch,<br/>same origin, CSRF header on writes)"]
        Problems["errors.ts, problems.ts<br/>typed problem details"]
    end
    Types --> Wrappers

    subgraph Apps["Apps"]
        Admin["admin"]
        Backoffice["back office"]
        Storefront["storefront"]
    end
    Wrappers -->|platform| Admin
    Wrappers -->|backoffice| Backoffice
    Wrappers -->|"storefront, and backoffice (demo start)"| Storefront
    Problems --> Admin
    Problems --> Backoffice

    subgraph Ci["CI (pr.yml)"]
        Stale1["Delete the documents, build,<br/>then git status on apps/api/openapi"]
        Stale2["pnpm api-client:check<br/>regenerates in memory and compares"]
    end
    Json -.-> Stale1
    Types -.-> Stale2

    classDef ours fill:#A0C4FB,stroke:#6A8BBF,color:#14315E
    classDef generated fill:#FFE86D,stroke:#CBB333,color:#574900
    classDef ci fill:#DDDDD8,stroke:#A8A8A0,color:#434339
    class Endpoints,Docs,Wrappers,Problems,Admin,Backoffice,Storefront ours
    class Json,Types generated
    class Stale1,Stale2 ci
```

## As built at M3

Three documents, served at `/api/openapi/{name}.json` and written to `apps/api/openapi` on build. The storefront app calls the storefront client for its stores and menus, and the back-office client for the demo start. A change to an endpoint's shape needs the documents and the generated types committed in the same change, or CI fails. The documents check runs in the .NET job and the client check in the web job, each when its files change.
