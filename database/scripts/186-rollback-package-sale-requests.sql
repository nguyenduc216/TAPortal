-- CUSTOMER-PORTAL-FOUNDATION - ROLLBACK of migrations/100-package-sale-requests.sql.
-- Drops the chosen sign-in names. Deploy the previous applications first: the current ones use the table.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.PackageSaleRequests', N'U') IS NOT NULL DROP TABLE dbo.PackageSaleRequests;
COMMIT;
PRINT N'186-rollback-package-sale-requests.sql: OK';
