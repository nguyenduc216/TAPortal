-- WEBSITE-TA Trợ lý AI thuế - ROLLBACK of migrations/110-website-tax-assistant-form.sql.
-- Drops dbo.WebsiteToolAiUsage.FormJson and .Reply (the kept forms and answers are lost).
-- Deploy the previous applications first: the current ones write these columns.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF COL_LENGTH(N'dbo.WebsiteToolAiUsage', N'FormJson') IS NOT NULL ALTER TABLE dbo.WebsiteToolAiUsage DROP COLUMN FormJson;
IF COL_LENGTH(N'dbo.WebsiteToolAiUsage', N'Reply') IS NOT NULL ALTER TABLE dbo.WebsiteToolAiUsage DROP COLUMN Reply;
COMMIT;
PRINT N'206-rollback-website-tax-assistant-form.sql: OK';
