-- Creates the application database, the four logins and their database users, and puts each user in its role.
-- Run as sa (or another sysadmin) before the migrations. Safe to run again: it creates what is missing and resets
-- the passwords. The roles, their permissions and row-level security come from the EF Core migrations. The logins'
-- language is us_english, so the app can tell constraint violations apart by the key named in the message.
--
-- sqlcmd reads these scripting variables from environment variables of the same name:
--   DEMO_DATABASE                the database name (Demo locally)
--   DEMO_TENANT_API_PASSWORD     tenant API login
--   DEMO_PLATFORM_API_PASSWORD   platform API login
--   DEMO_JOBS_PASSWORD           jobs login
--   DEMO_MIGRATOR_PASSWORD       migrations login
-- The values are inserted as text, so a password must not contain a single quote.

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_ID(N'$(DEMO_DATABASE)') IS NULL
    CREATE DATABASE [$(DEMO_DATABASE)];
GO

-- Reports read while orders are placed, so reading must not wait for writing (D5.2). Azure SQL has this on by default.
IF EXISTS (SELECT 1 FROM sys.databases WHERE name = N'$(DEMO_DATABASE)' AND is_read_committed_snapshot_on = 0)
    ALTER DATABASE [$(DEMO_DATABASE)] SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE;
GO

IF SUSER_ID(N'demo_tenant_api') IS NULL
    CREATE LOGIN [demo_tenant_api] WITH PASSWORD = N'$(DEMO_TENANT_API_PASSWORD)', DEFAULT_DATABASE = [$(DEMO_DATABASE)], DEFAULT_LANGUAGE = [us_english], CHECK_POLICY = ON;
ELSE
    ALTER LOGIN [demo_tenant_api] WITH PASSWORD = N'$(DEMO_TENANT_API_PASSWORD)', DEFAULT_LANGUAGE = [us_english];

IF SUSER_ID(N'demo_platform_api') IS NULL
    CREATE LOGIN [demo_platform_api] WITH PASSWORD = N'$(DEMO_PLATFORM_API_PASSWORD)', DEFAULT_DATABASE = [$(DEMO_DATABASE)], DEFAULT_LANGUAGE = [us_english], CHECK_POLICY = ON;
ELSE
    ALTER LOGIN [demo_platform_api] WITH PASSWORD = N'$(DEMO_PLATFORM_API_PASSWORD)', DEFAULT_LANGUAGE = [us_english];

IF SUSER_ID(N'demo_jobs') IS NULL
    CREATE LOGIN [demo_jobs] WITH PASSWORD = N'$(DEMO_JOBS_PASSWORD)', DEFAULT_DATABASE = [$(DEMO_DATABASE)], DEFAULT_LANGUAGE = [us_english], CHECK_POLICY = ON;
ELSE
    ALTER LOGIN [demo_jobs] WITH PASSWORD = N'$(DEMO_JOBS_PASSWORD)', DEFAULT_LANGUAGE = [us_english];

IF SUSER_ID(N'demo_migrator') IS NULL
    CREATE LOGIN [demo_migrator] WITH PASSWORD = N'$(DEMO_MIGRATOR_PASSWORD)', DEFAULT_DATABASE = [$(DEMO_DATABASE)], DEFAULT_LANGUAGE = [us_english], CHECK_POLICY = ON;
ELSE
    ALTER LOGIN [demo_migrator] WITH PASSWORD = N'$(DEMO_MIGRATOR_PASSWORD)', DEFAULT_LANGUAGE = [us_english];
GO

USE [$(DEMO_DATABASE)];
GO

IF DATABASE_PRINCIPAL_ID(N'demo_tenant_api') IS NULL
    CREATE USER [demo_tenant_api] FOR LOGIN [demo_tenant_api] WITH DEFAULT_SCHEMA = [app];
ELSE
    ALTER USER [demo_tenant_api] WITH LOGIN = [demo_tenant_api];
IF DATABASE_PRINCIPAL_ID(N'demo_platform_api') IS NULL
    CREATE USER [demo_platform_api] FOR LOGIN [demo_platform_api] WITH DEFAULT_SCHEMA = [platform];
ELSE
    ALTER USER [demo_platform_api] WITH LOGIN = [demo_platform_api];
IF DATABASE_PRINCIPAL_ID(N'demo_jobs') IS NULL
    CREATE USER [demo_jobs] FOR LOGIN [demo_jobs] WITH DEFAULT_SCHEMA = [app];
ELSE
    ALTER USER [demo_jobs] WITH LOGIN = [demo_jobs];
IF DATABASE_PRINCIPAL_ID(N'demo_migrator') IS NULL
    CREATE USER [demo_migrator] FOR LOGIN [demo_migrator] WITH DEFAULT_SCHEMA = [dbo];
ELSE
    ALTER USER [demo_migrator] WITH LOGIN = [demo_migrator];

-- The migrations create these roles too, so either may run first on a new database.
IF DATABASE_PRINCIPAL_ID(N'app_tenant_api') IS NULL CREATE ROLE [app_tenant_api];
IF DATABASE_PRINCIPAL_ID(N'app_platform_api') IS NULL CREATE ROLE [app_platform_api];
IF DATABASE_PRINCIPAL_ID(N'app_jobs') IS NULL CREATE ROLE [app_jobs];
IF DATABASE_PRINCIPAL_ID(N'rls_cross_tenant') IS NULL CREATE ROLE [rls_cross_tenant];

IF IS_ROLEMEMBER(N'app_tenant_api', N'demo_tenant_api') = 0 ALTER ROLE [app_tenant_api] ADD MEMBER [demo_tenant_api];
IF IS_ROLEMEMBER(N'app_platform_api', N'demo_platform_api') = 0 ALTER ROLE [app_platform_api] ADD MEMBER [demo_platform_api];
IF IS_ROLEMEMBER(N'app_jobs', N'demo_jobs') = 0 ALTER ROLE [app_jobs] ADD MEMBER [demo_jobs];
IF IS_ROLEMEMBER(N'rls_cross_tenant', N'demo_platform_api') = 0 ALTER ROLE [rls_cross_tenant] ADD MEMBER [demo_platform_api];
IF IS_ROLEMEMBER(N'rls_cross_tenant', N'demo_jobs') = 0 ALTER ROLE [rls_cross_tenant] ADD MEMBER [demo_jobs];
IF IS_ROLEMEMBER(N'db_owner', N'demo_migrator') = 0 ALTER ROLE [db_owner] ADD MEMBER [demo_migrator];
-- Data steps in migrations must see every tenant's rows. As db_owner it could turn the policy off anyway.
IF IS_ROLEMEMBER(N'rls_cross_tenant', N'demo_migrator') = 0 ALTER ROLE [rls_cross_tenant] ADD MEMBER [demo_migrator];

-- The performance page counts the rows a query reads, which are in its plan (D13.1). That database has one restaurant, so
-- a plan can't tell anyone about another.
IF N'$(DEMO_DATABASE)' LIKE N'%Performance'
    GRANT SHOWPLAN TO [demo_tenant_api];
GO
