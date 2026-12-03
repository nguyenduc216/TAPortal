-- SERVICE-PACKAGES - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/098-customer-webhooks-and-api.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
PRINT N'=== CUSTOMER WEBHOOKS AND API VERIFY ===';
IF OBJECT_ID(N'dbo.CustomerWebhooks', N'U') IS NULL AND OBJECT_ID(N'dbo.CustomerWebhookDeliveries', N'U') IS NULL AND OBJECT_ID(N'dbo.CustomerApiKeys', N'U') IS NULL
BEGIN
    PRINT N'INFO: customer webhook/API tables do not exist';
    PRINT N'VERIFY_STATUS=NOT_APPLIED';
    RETURN;
END
DECLARE @fail int = 0;
IF OBJECT_ID(N'dbo.CustomerWebhooks', N'U') IS NOT NULL PRINT N'PASS: dbo.CustomerWebhooks'; ELSE BEGIN PRINT N'FAIL: dbo.CustomerWebhooks'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.CustomerWebhookDeliveries', N'U') IS NOT NULL PRINT N'PASS: dbo.CustomerWebhookDeliveries'; ELSE BEGIN PRINT N'FAIL: dbo.CustomerWebhookDeliveries'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.UQ_CWD_EventKey', N'UQ') IS NOT NULL PRINT N'PASS: UQ_CWD_EventKey'; ELSE BEGIN PRINT N'FAIL: UQ_CWD_EventKey'; SET @fail += 1; END
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_CWD_Due' AND object_id = OBJECT_ID(N'dbo.CustomerWebhookDeliveries')) PRINT N'PASS: IX_CWD_Due'; ELSE BEGIN PRINT N'FAIL: IX_CWD_Due'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.CustomerApiKeys', N'U') IS NOT NULL PRINT N'PASS: dbo.CustomerApiKeys'; ELSE BEGIN PRINT N'FAIL: dbo.CustomerApiKeys'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.UQ_CAK_Hash', N'UQ') IS NOT NULL PRINT N'PASS: UQ_CAK_Hash'; ELSE BEGIN PRINT N'FAIL: UQ_CAK_Hash'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
