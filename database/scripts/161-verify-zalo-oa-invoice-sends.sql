-- CUSTOMER-PORTAL-FOUNDATION - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/087-zalo-oa-invoice-sends.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
PRINT N'=== ZALO OA INVOICE SENDS VERIFY ===';
IF OBJECT_ID(N'dbo.ZaloOaInvoiceSends', N'U') IS NULL
BEGIN
    PRINT N'INFO: dbo.ZaloOaInvoiceSends does not exist';
    PRINT N'VERIFY_STATUS=NOT_APPLIED';
    RETURN;
END
DECLARE @fail int = 0;
IF COL_LENGTH(N'dbo.ZaloOaInvoiceSends', N'OrderId') IS NOT NULL PRINT N'PASS: OrderId'; ELSE BEGIN PRINT N'FAIL: OrderId'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.ZaloOaInvoiceSends', N'UserId') IS NOT NULL PRINT N'PASS: UserId'; ELSE BEGIN PRINT N'FAIL: UserId'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.ZaloOaInvoiceSends', N'Result') IS NOT NULL PRINT N'PASS: Result'; ELSE BEGIN PRINT N'FAIL: Result'; SET @fail += 1; END
IF EXISTS (SELECT 1 FROM sys.key_constraints WHERE name = N'PK_ZaloOaInvoiceSends' AND parent_object_id = OBJECT_ID(N'dbo.ZaloOaInvoiceSends'))
    PRINT N'PASS: PK_ZaloOaInvoiceSends'; ELSE BEGIN PRINT N'FAIL: PK_ZaloOaInvoiceSends missing'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
