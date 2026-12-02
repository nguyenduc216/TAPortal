-- CUSTOMER-PORTAL-FOUNDATION - ROLLBACK of migrations/087-zalo-oa-invoice-sends.sql.
-- Drops dbo.ZaloOaInvoiceSends (which issued invoices were sent in the Zalo chat). Deploy the previous TAPortal.Webhooks first:
-- the current one uses this table.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.ZaloOaInvoiceSends', N'U') IS NOT NULL DROP TABLE dbo.ZaloOaInvoiceSends;
COMMIT;
PRINT N'162-rollback-zalo-oa-invoice-sends.sql: OK';
