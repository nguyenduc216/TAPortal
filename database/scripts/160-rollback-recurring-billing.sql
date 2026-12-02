-- CUSTOMER-PORTAL-FOUNDATION - ROLLBACK of migrations/086-recurring-billing.sql.
-- Drops dbo.CustomerRecurringRuns and dbo.CustomerRecurringPlans (the "Thu định kỳ" table and its monthly send status).
-- Orders already made from it stay in dbo.CustomerOrders. Deploy the previous TACustomerPortal.Web first: the current one uses these tables.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.CustomerRecurringRuns', N'U') IS NOT NULL DROP TABLE dbo.CustomerRecurringRuns;
IF OBJECT_ID(N'dbo.CustomerRecurringPlans', N'U') IS NOT NULL DROP TABLE dbo.CustomerRecurringPlans;
COMMIT;
PRINT N'160-rollback-recurring-billing.sql: OK';
