-- Two tenants for tests/security/cross-host.spec.ts, each with its primary host under the base domain. Safe to run
-- again: it adds only what is missing. Run as sa against the Demo database; docs/agent-checks.md has the command.
--
-- sqlcmd variable: APP_BASE_DOMAIN, the base domain Caddy serves (demo.localhost locally).

SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Tenants TABLE (Slug nvarchar(63) NOT NULL, Name nvarchar(200) NOT NULL);
INSERT INTO @Tenants (Slug, Name) VALUES (N'smoke-a', N'Smoke A'), (N'smoke-b', N'Smoke B');

BEGIN TRANSACTION;

INSERT INTO platform.Tenant (Id, Slug, Name, Market, Currency, TimeZone, Status, IsSeeded, CreatedAtUtc, UpdatedAtUtc)
SELECT NEWID(), t.Slug, t.Name, 'US', 'USD', 'America/New_York', 'Active', 0, SYSUTCDATETIME(), SYSUTCDATETIME()
FROM @Tenants AS t
WHERE NOT EXISTS (SELECT 1 FROM platform.Tenant AS existing WHERE existing.Slug = t.Slug);

INSERT INTO platform.TenantHost (Id, TenantId, Host, IsPrimary, CreatedAtUtc, UpdatedAtUtc)
SELECT NEWID(), tenant.Id, CONCAT(t.Slug, N'.', N'$(APP_BASE_DOMAIN)'), 1, SYSUTCDATETIME(), SYSUTCDATETIME()
FROM @Tenants AS t
JOIN platform.Tenant AS tenant ON tenant.Slug = t.Slug
WHERE NOT EXISTS (SELECT 1 FROM platform.TenantHost AS existing WHERE existing.TenantId = tenant.Id);

COMMIT;

SELECT CONCAT(N'smoke tenants=', COUNT(*)) FROM platform.Tenant WHERE Slug IN (N'smoke-a', N'smoke-b');
SELECT CONCAT(N'smoke host=', host.Host)
FROM platform.TenantHost AS host
JOIN platform.Tenant AS tenant ON tenant.Id = host.TenantId
WHERE tenant.Slug IN (N'smoke-a', N'smoke-b')
ORDER BY host.Host;
