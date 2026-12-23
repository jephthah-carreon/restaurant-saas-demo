-- Keeps Harbor Grill Austin and Sunrise Noodle Bar Sydney open day and night, so the specs that place orders
-- (support/ordering.ts) work whatever the time is.
-- Safe to run again. Run as sa against a seeded Demo database; docs/agent-checks.md has the command.

SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Stores table (Tenant nvarchar(63), Store nvarchar(63));
INSERT INTO @Stores VALUES (N'harbor-grill', N'austin'), (N'sunrise', N'sydney');

DECLARE @Tenant nvarchar(63), @Store nvarchar(63), @TenantId uniqueidentifier, @StoreId uniqueidentifier;
WHILE EXISTS (SELECT 1 FROM @Stores)
BEGIN
    SELECT TOP (1) @Tenant = Tenant, @Store = Store FROM @Stores;
    DELETE FROM @Stores WHERE Tenant = @Tenant;

    SET @TenantId = (SELECT Id FROM platform.Tenant WHERE Slug = @Tenant);
    IF @TenantId IS NULL THROW 50000, 'Seed the demo restaurants first.', 1;
    EXEC sys.sp_set_session_context @key = N'TenantId', @value = @TenantId;
    SET @StoreId = (SELECT Id FROM app.Store WHERE Slug = @Store);

    BEGIN TRANSACTION;

    DELETE FROM app.StoreOpeningPeriod WHERE StoreId = @StoreId;
    INSERT INTO app.StoreOpeningPeriod (Id, TenantId, StoreId, Day, OpensAt, ClosesAt, CreatedAtUtc, UpdatedAtUtc)
    SELECT NEWID(), @TenantId, @StoreId, Day, '00:00', '00:00', SYSUTCDATETIME(), SYSUTCDATETIME()
    FROM (VALUES ('Sunday'), ('Monday'), ('Tuesday'), ('Wednesday'), ('Thursday'), ('Friday'), ('Saturday')) AS days (Day);

    COMMIT;

    SELECT CONCAT(@Store, N' open days=', COUNT(*)) FROM app.StoreOpeningPeriod WHERE StoreId = @StoreId;
END
