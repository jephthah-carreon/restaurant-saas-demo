# B1 Project map

The .NET projects and the references allowed between them (C4 level 3: the parts inside one container). Every arrow is a project reference, and `ProjectReferenceTests` checks that the `.csproj` files have no references outside these. `DependencyRuleTests` also checks the code itself:

- Platform never depends on Features or restaurant types.
- Only Api and Worker depend on Integrations.
- Only Integrations uses vendor SDKs such as Stripe and Resend.
- Only the connection factory in Demo.Data makes or opens SQL connections or reads connection strings; nothing else builds a bulk copy or data adapter from a connection string.
- Only `DemoDbContextOptions` points EF Core at SQL Server.
- A Features module uses no other, except that Ordering uses Menus and Taxes, Payments uses Ordering, and Performance uses Reporting.

**Decisions:** D4.2, D4.4, D22.1, D22.2, D22.3
**Key:** blue = hosts · yellow = libraries · grey = tests · dashed = checked by tests

```mermaid
flowchart TB
    classDef host fill:#A0C4FB,stroke:#6A8BBF,color:#14315E
    classDef lib fill:#FFE86D,stroke:#CBB333,color:#574900
    classDef test fill:#DDDDD8,stroke:#A8A8A0,color:#434339
    api[Demo.Api<br/>host: DI, middleware, route groups, hubs]:::host
    worker[Demo.Worker<br/>host for scheduled jobs]:::host
    seed[Demo.Seed<br/>demo data, presets,<br/>1M-order generator]:::lib
    jobs[Demo.Jobs<br/>plain job classes]:::lib
    integrations[Demo.Integrations<br/>Stripe, R2, SkiaSharp, Resend,<br/>Turnstile, profanity filter]:::lib
    features[Demo.Features<br/>modules: Menus, Taxes, Ordering,<br/>Payments, Reporting, ...]:::lib
    data[Demo.Data<br/>EF Core DbContext, configurations,<br/>migrations, connection factory,<br/>tenant catalog, SQL app lock]:::lib
    platform[Demo.Platform<br/>reusable: tenancy, identity, RBAC, audit,<br/>outbox, problem details, Money,<br/>outside-service interfaces, telemetry]:::lib
    tests[Unit, integration and<br/>architecture tests]:::test
    api --> features
    api --> integrations
    api --> data
    api --> platform
    worker --> jobs
    worker --> integrations
    worker --> data
    worker --> platform
    seed --> features
    seed --> data
    seed --> platform
    jobs --> data
    jobs --> platform
    integrations -->|implements restaurant interfaces| features
    integrations --> platform
    features --> data
    features --> platform
    data --> platform
    tests -.->|check the allowed references| api
```

## As built at M0

All eight projects exist under [`apps/api/src`](../../apps/api/src), and the arrows above are exactly the references in their `.csproj` files. [`ProjectReferenceTests`](../../apps/api/tests/Demo.ArchitectureTests/ProjectReferenceTests.cs) fails the test run on any reference not in this map, and [`DependencyRuleTests`](../../apps/api/tests/Demo.ArchitectureTests/DependencyRuleTests.cs) on any type that breaks the rules above. Demo.Features, Demo.Integrations and Demo.Seed had no code then. The others held the M0 skeleton: the API host, the worker running `HeartbeatJob` from Demo.Jobs, and the SQL app lock in Demo.Data. The rest of what the boxes list arrives from M1 onwards.

From M1, Demo.Data also holds `DemoDbContext` with its configurations and migrations, the connection factory and the tenant catalog, and Demo.Platform the tenancy entities and `ICurrentActor`. From M3, Demo.Features has its first code: the menu resolver and the tax calculator, and Demo.Integrations, which sends email since M1, also processes and stores the menu photos. Demo.Seed adds the demo restaurants with their menus, hours and taxes. From M4, Demo.Features also holds pricing, checkout, refunds and the payment events, and Demo.Integrations the payment providers and the text filter.
