-- CUSTOMER-PORTAL-FOUNDATION - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/076-web-push.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
PRINT N'=== CUSTOMER WEB PUSH VERIFY ===';
IF OBJECT_ID(N'dbo.CustomerPushSubscriptions', N'U') IS NULL AND OBJECT_ID(N'dbo.CustomerPushPreferences', N'U') IS NULL
BEGIN
    PRINT N'INFO: dbo.CustomerPushSubscriptions / dbo.CustomerPushPreferences do not exist';
    PRINT N'VERIFY_STATUS=NOT_APPLIED';
    RETURN;
END
DECLARE @fail int = 0;
IF COL_LENGTH(N'dbo.CustomerPushSubscriptions', N'EndpointHash') IS NOT NULL AND COL_LENGTH(N'dbo.CustomerPushSubscriptions', N'P256dh') IS NOT NULL
        AND COL_LENGTH(N'dbo.CustomerPushSubscriptions', N'Auth') IS NOT NULL AND COL_LENGTH(N'dbo.CustomerPushSubscriptions', N'FailCount') IS NOT NULL
    PRINT N'PASS: columns'; ELSE BEGIN PRINT N'FAIL: columns missing'; SET @fail += 1; END
IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.CustomerPushSubscriptions') AND name = N'UX_CPS_Push_Device' AND is_unique = 1)
    PRINT N'PASS: UX_CPS_Push_Device unique'; ELSE BEGIN PRINT N'FAIL: UX_CPS_Push_Device missing'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.FK_CPS_Push_Customer', N'F') IS NOT NULL AND OBJECT_ID(N'dbo.FK_CPS_Push_User', N'F') IS NOT NULL
    PRINT N'PASS: foreign keys'; ELSE BEGIN PRINT N'FAIL: foreign keys missing'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.CustomerPushPreferences', N'PushEnabled') IS NOT NULL AND OBJECT_ID(N'dbo.FK_CPP_User', N'F') IS NOT NULL
        AND OBJECT_ID(N'dbo.DF_CPP_PushEnabled', N'D') IS NOT NULL
    PRINT N'PASS: dbo.CustomerPushPreferences'; ELSE BEGIN PRINT N'FAIL: dbo.CustomerPushPreferences missing or wrong'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.WebPushKeys', N'U') IS NOT NULL
    PRINT N'PASS: dbo.WebPushKeys (059) present'; ELSE BEGIN PRINT N'FAIL: dbo.WebPushKeys missing'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
