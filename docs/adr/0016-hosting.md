# ADR-0016: Hosting: local first, then one VPS behind Cloudflare with SQL Server Express

- **Status:** Proposed (to be accepted at go-live, M6)
- **Date:** 2026-12-06
- **References:** D19.1, D3.3, D25.7, D25.8, R12

## Context

The public demo has to run all day for reviewers at the lowest steady cost. It needs wildcard tenant subdomains with HTTPS, WebSockets for realtime updates, a SQL Server database with columnstore for reporting, and the background worker ([ADR-0002](0002-deployables.md)). Nothing needs to be public until the product works end to end. SQL Server containers run only on x86-64 hosts, which rules out ARM servers.

## Decision

**Until go-live (M0–M5), everything runs locally** in Docker Compose, built to behave like production:

- Caddy serves HTTPS with its own local certificate on `demo.localhost`, `{tenant}.demo.localhost` and `admin.demo.localhost`, so host-based cookies and cross-site request forgery (CSRF) defences can be tested locally and in CI once sign-in exists (M1). The real domain is one setting (`APP_BASE_DOMAIN` in `.env`).
- SQL Server runs as the **Developer** edition by default, with Enterprise-level features. One setting (`MSSQL_PID`) switches it to **Express**, and the integration tests always run on Express, the production edition.

**At go-live (M6), one Linux x86-64 VPS behind Cloudflare Free:**

- **Server:** IONOS VPS L+ in a US datacenter: 4 vCores, 8 GB RAM, 240 GB NVMe, about ₱1,525 ($25) a month, cancel monthly. Runner-up: OVHcloud US VPS-2, about ₱519 ($8.50) a month.
- **Edge:** Cloudflare Free proxies a wildcard `*.<domain>` and gives browsers a free certificate for it. Traffic from Cloudflare to the server is encrypted too: Caddy holds a wildcard certificate issued by Cloudflare for this purpose (an Origin CA certificate), and Cloudflare checks it on every request (SSL mode "Full (strict)"). The firewall accepts ports 80 and 443 only from Cloudflare, SSH by key only, and the SQL port is never published.
- **Containers (Compose):** Caddy (the four apps and the reverse proxy), the API (including its realtime connections), the worker, and **SQL Server 2025 Express** capped at about 2,500 MB.
- **Backups:** the worker writes a nightly `BACKUP DATABASE` to disk, compresses it and uploads it to Cloudflare R2 (free up to 10 GB), keeping 7–14 days.
- **Migrations are edition-aware** (built with the first migrations): one helper checks `SERVERPROPERTY('EngineEdition')` and adds `ONLINE = ON` to index operations on Enterprise, Developer and Azure SQL, and the plain form on Express. The same migrations run online on Azure SQL or Enterprise. Resumable index operations aren't used: SQL Server refuses them inside a transaction, and EF Core runs each migration in one.

Prices are converted at ₱61 = $1 (2 Dec 2026); check them on the day of purchase.

## Options considered

- **One VPS + Cloudflare + SQL Express (chosen).** About ₱1,586 ($26) a month with the domain, about ₱18,361 ($301) in the first year plus tax. Everything, including WebSockets, is served from one place.
- **Azure PaaS: App Service B2 + Azure SQL S3.** S3 is the smallest tier of the fixed-size (DTU) pricing model that supports columnstore. About ₱10,675 ($175) a month, about ₱128,100 ($2,100) a year. Managed patching and backups, at roughly seven times the cost.
- **Azure PaaS without columnstore: App Service B1 + Azure SQL S0.** About ₱1,830 ($30) a month, but reporting loses the columnstore the demo shows off.
- **One Azure VM running the same Compose stack.** About ₱4,331 ($71) a month on a one-year reservation; same operations work as the VPS at nearly three times the price.
- **Other VPS providers.** Hetzner's US prices rose to about ₱4,453 ($73) a month in 2026; Contabo is cheapest on paper but its plans are oversold; Hostinger's low price needs 24 months paid upfront; Oracle's free tier is ARM or under 2 GB of RAM.
- **Hosting the frontends on a static host such as Vercel.** Not chosen: the API's WebSockets and cookies are simpler with every host behind one proxy.

## Trade-offs

- Express caps SQL Server at 4 cores, a 1,410 MB buffer pool and 50 GB per database, and runs columnstore batch mode on one thread. Reporting has to fit inside that; the M5 performance check runs on Express with the VPS's limits.
- One server is one point of failure. For a demo, uptime checks, nightly backups and a practised restore are enough; there is no staging environment.
- Patching the OS, Docker and SQL Server is manual work that PaaS would take on.
- Developer edition locally means a feature can work on a laptop and fail in production. Running the integration tests on Express closes that gap now; the migration helper will close it for index changes.

## Consequences

- No hosting fees until go-live: M0–M5 save about ₱5,300–7,600 ($87–125).
- Go-live (M6) carries the checks that need a public domain: DNS and certificates, payment webhooks and Apple Pay domain registration, email sending-domain records, edge rate limits, and a rollback plan.
- Azure stays a costed, documented alternative, with infrastructure files planned for `deploy/azure/` and an optional one-day proof (about ₱366, $6).
- Revisit if the demo needs more than one server, if Express limits are hit, or if a client asks for Azure specifically.
