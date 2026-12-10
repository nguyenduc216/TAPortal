-- ZALO-MINI-APP "Chỉ gửi qua ZNS" - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/108-zalo-zns-only.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
IF COL_LENGTH(N'dbo.Customers', N'ZaloZnsOnly') IS NULL
BEGIN PRINT N'VERIFY_STATUS=NOT_APPLIED'; RETURN; END
DECLARE @fail int = 0;
PRINT N'PASS: Customers.ZaloZnsOnly';
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Customers') AND name = N'ZaloZnsOnly' AND is_nullable = 0)
    PRINT N'PASS: Customers.ZaloZnsOnly NOT NULL'; ELSE BEGIN PRINT N'FAIL: Customers.ZaloZnsOnly NOT NULL'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.DF_Customers_ZaloZnsOnly', N'D') IS NOT NULL
    PRINT N'PASS: DF_Customers_ZaloZnsOnly'; ELSE BEGIN PRINT N'FAIL: DF_Customers_ZaloZnsOnly'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
