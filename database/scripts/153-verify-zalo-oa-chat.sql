-- ZALO-MINI-APP - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/083-zalo-oa-chat.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
PRINT N'=== ZALO OA CHAT VERIFY ===';
IF OBJECT_ID(N'dbo.ZaloOaEvents', N'U') IS NULL AND OBJECT_ID(N'dbo.ZaloOaUsers', N'U') IS NULL AND OBJECT_ID(N'dbo.ZaloOaOrderSends', N'U') IS NULL
BEGIN
    PRINT N'INFO: Zalo OA chat tables do not exist';
    PRINT N'VERIFY_STATUS=NOT_APPLIED';
    RETURN;
END
DECLARE @fail int = 0;
IF OBJECT_ID(N'dbo.ZaloOaEvents', N'U') IS NOT NULL PRINT N'PASS: dbo.ZaloOaEvents'; ELSE BEGIN PRINT N'FAIL: dbo.ZaloOaEvents missing'; SET @fail += 1; END
IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.ZaloOaEvents') AND name = N'UX_ZaloOaEvents_MessageId' AND is_unique = 1)
    PRINT N'PASS: UX_ZaloOaEvents_MessageId'; ELSE BEGIN PRINT N'FAIL: UX_ZaloOaEvents_MessageId missing'; SET @fail += 1; END
IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.ZaloOaEvents') AND name = N'IX_ZaloOaEvents_Pending')
    PRINT N'PASS: IX_ZaloOaEvents_Pending'; ELSE BEGIN PRINT N'FAIL: IX_ZaloOaEvents_Pending missing'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.ZaloOaUsers', N'U') IS NOT NULL PRINT N'PASS: dbo.ZaloOaUsers'; ELSE BEGIN PRINT N'FAIL: dbo.ZaloOaUsers missing'; SET @fail += 1; END
IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.ZaloOaUsers') AND name = N'IX_ZaloOaUsers_Phone')
    PRINT N'PASS: IX_ZaloOaUsers_Phone'; ELSE BEGIN PRINT N'FAIL: IX_ZaloOaUsers_Phone missing'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.ZaloOaOrderSends', N'U') IS NOT NULL PRINT N'PASS: dbo.ZaloOaOrderSends'; ELSE BEGIN PRINT N'FAIL: dbo.ZaloOaOrderSends missing'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
