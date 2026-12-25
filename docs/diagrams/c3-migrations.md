# C3 Migrations: bundle, Compose and edition-aware indexes

How the schema reaches a database. Migrations are compiled into a single EF Core bundle in the API's image build, and a one-shot `migrate` container runs it before the seed, the API and the worker start. Tenants are found through the catalog of placements. All but the performance restaurant's point at the shared database; the Compose profile `performance` runs the same bundle once more for its own. The migration SQL generator builds an index online only where the edition allows it, so the same bundle runs on Developer locally and on Express in production.

**Decisions:** D6.2, D16.1, ADR-0004, ADR-0016
**Key:** blue = our code · grey = containers · yellow = database · solid arrow = runs or reads · dashed arrow = configures

```mermaid
flowchart LR
    subgraph Build["Image build (apps/api/Dockerfile)"]
        Migrations["Demo.Data migrations<br/>(EF Core, C#)"]
        Bundle["bundle-migrations stage<br/>dotnet ef migrations bundle"]
        Image["migrate image<br/>efbundle on the .NET runtime"]
        Migrations --> Bundle --> Image
    end

    subgraph Compose["docker compose up"]
        SqlInit["sql-init<br/>db/provision.sql as sa:<br/>database, logins, roles"]
        Migrate["migrate<br/>efbundle as demo_migrator"]
        Seed["seed"]
        Api["api"]
        Worker["worker"]
        SqlInit --> Migrate
        Migrate --> Seed
        Seed --> Api
        Migrate --> Worker
    end

    subgraph Sql["SQL Server"]
        Main[("Demo database<br/>platform schema: tenants, placements<br/>app schema: tenant rows under RLS")]
    end

    Image --> Migrate
    Migrate -->|"applies pending migrations<br/>in one transaction each"| Main

    subgraph Generator["EditionAwareMigrationsSqlGenerator"]
        Check{"Index marked<br/>IsCreatedOnline()?"}
        Edition{"Edition at run time:<br/>Enterprise, Developer,<br/>Azure SQL?"}
        Online["CREATE INDEX ... WITH (ONLINE = ON)"]
        Plain["CREATE INDEX (plain)"]
        Check -->|yes| Edition
        Check -->|no| Plain
        Edition -->|yes| Online
        Edition -->|"no (Express)"| Plain
    end
    Bundle -.->|"built with"| Generator

    subgraph Catalog["Tenant catalog"]
        Placement["TenantPlacementInfo, read from the placements table<br/>DatabaseKey, Region, Tier, State"]
        Factory["Connection factory<br/>DatabaseKey to connection string"]
        Placement --> Factory
    end
    Api -->|"tenant id to placement<br/>(cached 5 minutes)"| Placement
    Factory --> Main
    Placement -->|"read from"| Main

    classDef ours fill:#A0C4FB,stroke:#6A8BBF,color:#14315E
    classDef db fill:#FFE86D,stroke:#CBB333,color:#574900
    classDef box fill:#DDDDD8,stroke:#A8A8A0,color:#434339
    class Migrations,Bundle,Check,Edition,Online,Plain,Placement,Factory ours
    class Main db
    class Image,SqlInit,Migrate,Seed,Api,Worker box
```

## As built at M2

Every placement uses the `main` database key, so there is one database. The bundle and the `migrate` service run locally and in CI, and CI builds the `migrate` image on every pull request that touches .NET code. The edition check runs inside each migration's transaction; resumable index builds aren't used because SQL Server refuses them inside a transaction.

Production (M6) runs the same `migrate` image before the new API version starts.

## As built at M8

There is a second database, `DemoPerformance`. The `performance` profile runs the same bundle for it and then fills it. The rest of the demo doesn't wait for that, so after an update the profile has to run again.
