-- WEBSITE-TA "Trợ lý AI" of the tax tool - ROLLBACK of migrations/109-website-tax-assistant.sql.
-- Drops dbo.WebsiteToolAiUsage and dbo.WebsiteToolSettings (usage history, settings and the stored key are lost).
-- Deploy the previous applications first, or leave them: without the tables the assistant stays hidden.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.WebsiteToolAiUsage', N'U') IS NOT NULL DROP TABLE dbo.WebsiteToolAiUsage;
IF OBJECT_ID(N'dbo.WebsiteToolSettings', N'U') IS NOT NULL DROP TABLE dbo.WebsiteToolSettings;
COMMIT;
PRINT N'204-rollback-website-tax-assistant.sql: OK';
