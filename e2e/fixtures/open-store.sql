-- Keeps Harbor Grill Austin open day and night, so tests/storefront/checkout.spec.ts and
-- tests/backoffice/live-board.spec.ts can order whatever the time is.
-- Safe to run again. Run as sa against a seeded Demo database; docs/agent-checks.md has the command.

SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @TenantId uniqueidentifier = (SELECT Id FROM platform.Tenant WHERE Slug = N'harbor-grill');
IF @TenantId IS NULL THROW 50000, 'Seed the demo restaurants first.', 1;
EXEC sys.sp_set_session_context @key = N'TenantId', @value = @TenantId;
DECLARE @StoreId uniqueidentifier = (SELECT Id FROM app.Store WHERE Slug = N'austin');

BEGIN TRANSACTION;

DELETE FROM app.StoreOpeningPeriod WHERE StoreId = @StoreId;
INSERT INTO app.StoreOpeningPeriod (Id, TenantId, StoreId, Day, OpensAt, ClosesAt, CreatedAtUtc, UpdatedAtUtc)
SELECT NEWID(), @TenantId, @StoreId, Day, '00:00', '00:00', SYSUTCDATETIME(), SYSUTCDATETIME()
FROM (VALUES ('Sunday'), ('Monday'), ('Tuesday'), ('Wednesday'), ('Thursday'), ('Friday'), ('Saturday')) AS days (Day);

COMMIT;

SELECT CONCAT(N'open days=', COUNT(*)) FROM app.StoreOpeningPeriod WHERE StoreId = @StoreId;
