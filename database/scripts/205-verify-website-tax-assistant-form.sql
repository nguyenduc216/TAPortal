-- WEBSITE-TA Trợ lý AI thuế, form kept per use - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/110-website-tax-assistant-form.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
IF COL_LENGTH(N'dbo.WebsiteToolAiUsage', N'FormJson') IS NULL AND COL_LENGTH(N'dbo.WebsiteToolAiUsage', N'Reply') IS NULL
BEGIN PRINT N'VERIFY_STATUS=NOT_APPLIED'; RETURN; END
DECLARE @fail int = 0;
IF COL_LENGTH(N'dbo.WebsiteToolAiUsage', N'FormJson') = 4000 PRINT N'PASS: WebsiteToolAiUsage.FormJson nvarchar(2000)'; ELSE BEGIN PRINT N'FAIL: WebsiteToolAiUsage.FormJson'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.WebsiteToolAiUsage', N'Reply') = 4000 PRINT N'PASS: WebsiteToolAiUsage.Reply nvarchar(2000)'; ELSE BEGIN PRINT N'FAIL: WebsiteToolAiUsage.Reply'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
