-- Keeps Harbor Grill's two stores and Sunrise Noodle Bar Sydney open day and night, so the specs that place orders
-- (support/ordering.ts) work whatever the time is. Chicago closes for the last ten minutes of Monday, which leaves
-- tests/backoffice/hours.spec.ts room to add hours. Sydney also has a holiday surcharge around today, since nobody can
-- change a shared restaurant's settings from the back office. Orders of earlier runs are taken off the kitchen board, which
-- shows only its 200 oldest.
-- Safe to run again. Run as sa against a seeded Demo database; docs/agent-checks.md has the command.

SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Stores table (Tenant nvarchar(63), Store nvarchar(63));
INSERT INTO @Stores VALUES (N'harbor-grill', N'austin'), (N'harbor-grill', N'chicago'), (N'sunrise', N'sydney');

DECLARE @Tenant nvarchar(63), @Store nvarchar(63), @TenantId uniqueidentifier, @StoreId uniqueidentifier;
WHILE EXISTS (SELECT 1 FROM @Stores)
BEGIN
    SELECT TOP (1) @Tenant = Tenant, @Store = Store FROM @Stores;
    DELETE FROM @Stores WHERE Tenant = @Tenant AND Store = @Store;

    SET @TenantId = (SELECT Id FROM platform.Tenant WHERE Slug = @Tenant);
    IF @TenantId IS NULL THROW 50000, 'Seed the demo restaurants first.', 1;
    EXEC sys.sp_set_session_context @key = N'TenantId', @value = @TenantId;
    SET @StoreId = (SELECT Id FROM app.Store WHERE Slug = @Store);

    BEGIN TRANSACTION;

    DELETE FROM app.StoreOpeningPeriod WHERE StoreId = @StoreId;
    INSERT INTO app.StoreOpeningPeriod (Id, TenantId, StoreId, Day, OpensAt, ClosesAt, CreatedAtUtc, UpdatedAtUtc)
    SELECT NEWID(), @TenantId, @StoreId, Day, '00:00', IIF(@Store = N'chicago' AND Day = 'Monday', '23:50', '00:00'),
        SYSUTCDATETIME(), SYSUTCDATETIME()
    FROM (VALUES ('Sunday'), ('Monday'), ('Tuesday'), ('Wednesday'), ('Thursday'), ('Friday'), ('Saturday')) AS days (Day);

    IF @Store = N'sydney'
        UPDATE app.StorePaymentSettings
        SET SurchargeName = N'Holiday surcharge', SurchargePercent = 10,
            SurchargeDates = (SELECT CONCAT(N'[', STRING_AGG(CONCAT(N'"', CONVERT(nvarchar(10), DATEADD(day, Days, SYSUTCDATETIME()), 23), N'"'), N','), N']')
                FROM (VALUES (-1), (0), (1), (2), (3), (4), (5), (6), (7)) AS around (Days))
        WHERE StoreId = @StoreId;

    UPDATE app.[Order] SET Status = IIF(Type = 'Delivery', 'Delivered', 'Completed'), UpdatedAtUtc = SYSUTCDATETIME()
    WHERE StoreId = @StoreId AND Status IN ('Paid', 'Preparing', 'Ready', 'OutForDelivery')
        AND PlacedAtUtc < DATEADD(minute, -10, SYSUTCDATETIME());

    COMMIT;

    SELECT CONCAT(@Store, N' open days=', COUNT(*)) FROM app.StoreOpeningPeriod WHERE StoreId = @StoreId;
END
