-- WEBSITE-TA - Trợ lý AI thuế: keep what the assistant filled, so TA Portal can reopen the tool with the same figures
-- (operator 2026-12-14: "bấm cái nút là nó sẽ tự bật ra cái trang tính toán và tự đưa đúng cái nội dung mà nó đã tư vấn vào").
--   dbo.WebsiteToolAiUsage.FormJson  form values Claude filled (industry codes, revenue, costs, options); NULL when nothing was filled
--   dbo.WebsiteToolAiUsage.Reply     the assistant's answer and its assumptions as shown to the visitor
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 109.
-- Adds two NULL columns; no row changes. Idempotent.
-- Verify: database/scripts/205-verify-website-tax-assistant-form.sql. Rollback: database/scripts/206-rollback-website-tax-assistant-form.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
-- Equivalent required positive guard: DB_NAME() = 'TAPortalSys'. No USE statement.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.WebsiteToolAiUsage', N'U') IS NULL
 THROW 51001, 'Precondition failed: dbo.WebsiteToolAiUsage missing (run 109 first); no changes executed', 1;
IF COL_LENGTH(N'dbo.WebsiteToolAiUsage', N'FormJson') IS NULL
BEGIN ALTER TABLE dbo.WebsiteToolAiUsage ADD FormJson nvarchar(2000) NULL; PRINT N'dbo.WebsiteToolAiUsage.FormJson added'; END
ELSE PRINT N'dbo.WebsiteToolAiUsage.FormJson exists';
IF COL_LENGTH(N'dbo.WebsiteToolAiUsage', N'Reply') IS NULL
BEGIN ALTER TABLE dbo.WebsiteToolAiUsage ADD Reply nvarchar(2000) NULL; PRINT N'dbo.WebsiteToolAiUsage.Reply added'; END
ELSE PRINT N'dbo.WebsiteToolAiUsage.Reply exists';
COMMIT;
PRINT N'110-website-tax-assistant-form.sql: OK';
