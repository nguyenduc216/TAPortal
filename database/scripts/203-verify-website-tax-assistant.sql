-- WEBSITE-TA "Trợ lý AI" of the tax tool - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/109-website-tax-assistant.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
IF OBJECT_ID(N'dbo.WebsiteToolSettings', N'U') IS NULL AND OBJECT_ID(N'dbo.WebsiteToolAiUsage', N'U') IS NULL
BEGIN PRINT N'VERIFY_STATUS=NOT_APPLIED'; RETURN; END
DECLARE @fail int = 0;
IF OBJECT_ID(N'dbo.WebsiteToolSettings', N'U') IS NOT NULL PRINT N'PASS: WebsiteToolSettings'; ELSE BEGIN PRINT N'FAIL: WebsiteToolSettings'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.WebsiteToolSettings', N'Secret') IS NOT NULL PRINT N'PASS: WebsiteToolSettings.Secret'; ELSE BEGIN PRINT N'FAIL: WebsiteToolSettings.Secret'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.WebsiteToolAiUsage', N'U') IS NOT NULL PRINT N'PASS: WebsiteToolAiUsage'; ELSE BEGIN PRINT N'FAIL: WebsiteToolAiUsage'; SET @fail += 1; END
DECLARE @c nvarchar(64);
DECLARE cols CURSOR LOCAL FAST_FORWARD FOR SELECT v FROM (VALUES (N'Tool'),(N'DeviceId'),(N'LocalId'),(N'FingerprintHash'),(N'IpHash'),(N'IpPrefix'),(N'UserAgent'),(N'Channel'),
    (N'InputText'),(N'Outcome'),(N'Summary'),(N'Revenue'),(N'BestKey'),(N'Model'),(N'InputTokens'),(N'OutputTokens'),(N'CostUsd'),(N'DurationMs'),(N'Error'),(N'CreatedAt')) x(v);
OPEN cols; FETCH NEXT FROM cols INTO @c;
WHILE @@FETCH_STATUS = 0
BEGIN
    IF COL_LENGTH(N'dbo.WebsiteToolAiUsage', @c) IS NULL BEGIN PRINT N'FAIL: WebsiteToolAiUsage.' + @c; SET @fail += 1; END
    FETCH NEXT FROM cols INTO @c;
END
CLOSE cols; DEALLOCATE cols;
IF (SELECT COUNT(1) FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.WebsiteToolAiUsage') AND name LIKE N'IX_WebsiteToolAiUsage_%') = 5
    PRINT N'PASS: 5 indexes'; ELSE BEGIN PRINT N'FAIL: indexes'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
