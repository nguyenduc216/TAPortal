-- SERVICE-PACKAGES - ROLLBACK of migrations/093-service-usage-ledger.sql.
-- Drops dbo.ServiceUsageEntries, dbo.ServiceUsageAlerts and dbo.ServiceUsageState. Transactions already taken from the
-- purchase lots (ServicePackagePurchases.TransactionsRemaining) are NOT given back by this script.
-- The applications wait for these tables (they read nothing before migration 093), so no redeploy is needed first.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.ServiceUsageEntries', N'U') IS NOT NULL DROP TABLE dbo.ServiceUsageEntries;
IF OBJECT_ID(N'dbo.ServiceUsageAlerts', N'U') IS NOT NULL DROP TABLE dbo.ServiceUsageAlerts;
IF OBJECT_ID(N'dbo.ServiceUsageState', N'U') IS NOT NULL DROP TABLE dbo.ServiceUsageState;
COMMIT;
PRINT N'174-rollback-service-usage-ledger.sql: OK';
