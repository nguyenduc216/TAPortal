-- CUSTOMER-PORTAL-FOUNDATION - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/082-order-invoice-issue-mode.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
PRINT N'=== ORDER INVOICE ISSUE MODE VERIFY ===';
IF COL_LENGTH(N'dbo.CustomerOrders', N'InvoiceIssueMode') IS NULL
BEGIN
    PRINT N'INFO: dbo.CustomerOrders.InvoiceIssueMode does not exist';
    PRINT N'VERIFY_STATUS=NOT_APPLIED';
    RETURN;
END
DECLARE @fail int = 0;
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.CustomerOrders') AND name = N'InvoiceIssueMode' AND is_nullable = 1)
    PRINT N'PASS: column nullable'; ELSE BEGIN PRINT N'FAIL: column not nullable'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.CK_CustomerOrders_InvoiceIssueMode', N'C') IS NOT NULL
    PRINT N'PASS: check'; ELSE BEGIN PRINT N'FAIL: check missing'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
