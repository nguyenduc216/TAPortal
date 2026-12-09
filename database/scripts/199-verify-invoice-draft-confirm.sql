-- INVOICE-DRAFT-CONFIRM - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/107-invoice-draft-confirm.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
IF COL_LENGTH(N'dbo.CustomerOrders', N'InvoiceBuyerCheck') IS NULL AND COL_LENGTH(N'dbo.CustomerOrders', N'InvoiceBuyerCheckAt') IS NULL
   AND COL_LENGTH(N'dbo.CustomerOrders', N'InvoiceBuyerNote') IS NULL AND OBJECT_ID(N'dbo.ZaloOaInvoiceDraftSends', N'U') IS NULL
BEGIN PRINT N'VERIFY_STATUS=NOT_APPLIED'; RETURN; END
DECLARE @fail int = 0;
IF COL_LENGTH(N'dbo.CustomerOrders', N'InvoiceBuyerCheck') IS NOT NULL PRINT N'PASS: CustomerOrders.InvoiceBuyerCheck'; ELSE BEGIN PRINT N'FAIL: CustomerOrders.InvoiceBuyerCheck'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.CustomerOrders', N'InvoiceBuyerCheckAt') IS NOT NULL PRINT N'PASS: CustomerOrders.InvoiceBuyerCheckAt'; ELSE BEGIN PRINT N'FAIL: CustomerOrders.InvoiceBuyerCheckAt'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.CustomerOrders', N'InvoiceBuyerNote') IS NOT NULL PRINT N'PASS: CustomerOrders.InvoiceBuyerNote'; ELSE BEGIN PRINT N'FAIL: CustomerOrders.InvoiceBuyerNote'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.ZaloOaInvoiceDraftSends', N'U') IS NOT NULL PRINT N'PASS: ZaloOaInvoiceDraftSends'; ELSE BEGIN PRINT N'FAIL: ZaloOaInvoiceDraftSends'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.ZaloOaInvoiceDraftSends', N'RemindedAt') IS NOT NULL PRINT N'PASS: ZaloOaInvoiceDraftSends.RemindedAt'; ELSE BEGIN PRINT N'FAIL: ZaloOaInvoiceDraftSends.RemindedAt'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
