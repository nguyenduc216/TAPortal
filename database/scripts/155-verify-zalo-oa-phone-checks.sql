-- ZALO-MINI-APP - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/084-zalo-oa-phone-checks.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
PRINT N'=== ZALO OA PHONE CHECKS VERIFY ===';
IF OBJECT_ID(N'dbo.ZaloOaPhoneChecks', N'U') IS NULL
BEGIN
    PRINT N'INFO: dbo.ZaloOaPhoneChecks does not exist';
    PRINT N'VERIFY_STATUS=NOT_APPLIED';
    RETURN;
END
DECLARE @fail int = 0;
IF COL_LENGTH(N'dbo.ZaloOaPhoneChecks', N'CodeHash') = 64 PRINT N'PASS: CodeHash char(64)'; ELSE BEGIN PRINT N'FAIL: CodeHash column'; SET @fail += 1; END
IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.ZaloOaPhoneChecks') AND name = N'IX_ZaloOaPhoneChecks_User')
    PRINT N'PASS: IX_ZaloOaPhoneChecks_User'; ELSE BEGIN PRINT N'FAIL: IX_ZaloOaPhoneChecks_User missing'; SET @fail += 1; END
IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.ZaloOaPhoneChecks') AND name = N'IX_ZaloOaPhoneChecks_Phone')
    PRINT N'PASS: IX_ZaloOaPhoneChecks_Phone'; ELSE BEGIN PRINT N'FAIL: IX_ZaloOaPhoneChecks_Phone missing'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
