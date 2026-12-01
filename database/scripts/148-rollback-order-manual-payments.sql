-- CUSTOMER-PORTAL-FOUNDATION - ROLLBACK of migrations/080-order-manual-payments.sql.
-- Drops dbo.CustomerOrderManualPayments: the record of which amounts were entered by hand is lost (orders keep PaidAmount and status).
-- Deploy the previous TACustomerPortal.Web first: the current one reads this table.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.CustomerOrderManualPayments', N'U') IS NOT NULL DROP TABLE dbo.CustomerOrderManualPayments;
COMMIT;
PRINT N'148-rollback-order-manual-payments.sql: OK';
