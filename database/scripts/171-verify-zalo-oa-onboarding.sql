-- CUSTOMER-PORTAL-FOUNDATION - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/092-zalo-oa-onboarding.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
IF OBJECT_ID(N'dbo.ZaloOaInvites', N'U') IS NULL AND COL_LENGTH(N'dbo.CustomerProducts', N'ShowOnZaloOa') IS NULL
BEGIN PRINT N'VERIFY_STATUS=NOT_APPLIED'; RETURN; END
DECLARE @fail int = 0;
IF OBJECT_ID(N'dbo.ZaloOaInvites', N'U') IS NOT NULL PRINT N'PASS: dbo.ZaloOaInvites'; ELSE BEGIN PRINT N'FAIL: dbo.ZaloOaInvites'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.ZaloOaInvites', N'Phone') IS NOT NULL PRINT N'PASS: Invites.Phone'; ELSE BEGIN PRINT N'FAIL: Invites.Phone'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.CustomerProducts', N'ShowOnZaloOa') IS NOT NULL PRINT N'PASS: Products.ShowOnZaloOa'; ELSE BEGIN PRINT N'FAIL: Products.ShowOnZaloOa'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
