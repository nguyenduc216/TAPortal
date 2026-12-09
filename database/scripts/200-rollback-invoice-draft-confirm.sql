-- INVOICE-DRAFT-CONFIRM - ROLLBACK of migrations/107-invoice-draft-confirm.sql.
-- Drops dbo.ZaloOaInvoiceDraftSends and dbo.CustomerOrders.InvoiceBuyerCheck/InvoiceBuyerCheckAt/InvoiceBuyerNote (the buyers' checks are lost).
-- Deploy the previous applications first: the current ones use them.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.ZaloOaInvoiceDraftSends', N'U') IS NOT NULL DROP TABLE dbo.ZaloOaInvoiceDraftSends;
IF COL_LENGTH(N'dbo.CustomerOrders', N'InvoiceBuyerNote') IS NOT NULL ALTER TABLE dbo.CustomerOrders DROP COLUMN InvoiceBuyerNote;
IF COL_LENGTH(N'dbo.CustomerOrders', N'InvoiceBuyerCheckAt') IS NOT NULL ALTER TABLE dbo.CustomerOrders DROP COLUMN InvoiceBuyerCheckAt;
IF COL_LENGTH(N'dbo.CustomerOrders', N'InvoiceBuyerCheck') IS NOT NULL ALTER TABLE dbo.CustomerOrders DROP COLUMN InvoiceBuyerCheck;
COMMIT;
PRINT N'200-rollback-invoice-draft-confirm.sql: OK';
