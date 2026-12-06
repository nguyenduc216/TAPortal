-- CUSTOMER-PORTAL-FOUNDATION - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/105-zalo-oa-company.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
IF COL_LENGTH(N'dbo.ZaloOaEvents', N'CustomerId') IS NULL AND COL_LENGTH(N'dbo.ZaloOaUsers', N'CustomerId') IS NULL
BEGIN PRINT N'VERIFY_STATUS=NOT_APPLIED'; RETURN; END
DECLARE @fail int = 0;
IF COL_LENGTH(N'dbo.ZaloOaEvents', N'CustomerId') IS NOT NULL PRINT N'PASS: ZaloOaEvents.CustomerId'; ELSE BEGIN PRINT N'FAIL: ZaloOaEvents.CustomerId'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.ZaloOaUsers', N'CustomerId') IS NOT NULL PRINT N'PASS: ZaloOaUsers.CustomerId'; ELSE BEGIN PRINT N'FAIL: ZaloOaUsers.CustomerId'; SET @fail += 1; END
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ZaloOaUsers_Customer' AND object_id = OBJECT_ID(N'dbo.ZaloOaUsers')) PRINT N'PASS: IX_ZaloOaUsers_Customer'; ELSE BEGIN PRINT N'FAIL: IX_ZaloOaUsers_Customer'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
