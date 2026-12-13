-- WEBSITE-TA - "Trợ lý AI" of the tax comparison tool /cong-cu/so-sanh-thue (operator 2026-12-13).
--   dbo.WebsiteToolSettings  settings of the website tools edited in TA Portal → Website TA → Trợ lý AI thuế
--                            (turns per device / IP / day, model, enabled). The Claude API key is kept in Secret,
--                            DPAPI-protected (LocalMachine) on the server; Value then holds only where it came from.
--   dbo.WebsiteToolAiUsage   one row per request to the assistant: device ids (cookie, browser storage, fingerprint
--                            hash), IP hash and /24 prefix, the visitor's description, outcome, tokens and estimated cost.
--                            Limits count the rows of the current Vietnam day; Portal shows the history and statistics.
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 108.
-- Creates two new tables and their indexes; no existing row changes. Idempotent.
-- Verify: database/scripts/203-verify-website-tax-assistant.sql. Rollback: database/scripts/204-rollback-website-tax-assistant.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
-- Equivalent required positive guard: DB_NAME() = 'TAPortalSys'. No USE statement.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.WebsiteToolSettings', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.WebsiteToolSettings (
        SettingKey varchar(64) NOT NULL CONSTRAINT PK_WebsiteToolSettings PRIMARY KEY,
        Value nvarchar(400) NULL,
        Secret varbinary(2048) NULL,
        UpdatedAt datetime2(0) NOT NULL CONSTRAINT DF_WebsiteToolSettings_UpdatedAt DEFAULT (SYSUTCDATETIME()),
        UpdatedBy nvarchar(64) NULL
    );
    PRINT N'dbo.WebsiteToolSettings created';
END ELSE PRINT N'dbo.WebsiteToolSettings exists';
IF OBJECT_ID(N'dbo.WebsiteToolAiUsage', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.WebsiteToolAiUsage (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_WebsiteToolAiUsage PRIMARY KEY,
        CreatedAt datetime2(3) NOT NULL CONSTRAINT DF_WebsiteToolAiUsage_CreatedAt DEFAULT (SYSUTCDATETIME()),
        Tool varchar(40) NOT NULL,
        DeviceId char(32) NOT NULL,
        LocalId char(32) NULL,
        FingerprintHash char(64) NULL,
        IpHash char(64) NULL,
        IpPrefix varchar(64) NULL,
        UserAgent nvarchar(400) NULL,
        Channel varchar(10) NOT NULL,
        InputText nvarchar(4000) NOT NULL,
        Outcome varchar(20) NOT NULL,
        Summary nvarchar(1000) NULL,
        Revenue decimal(19,0) NULL,
        BestKey varchar(20) NULL,
        Model varchar(64) NOT NULL,
        InputTokens int NOT NULL CONSTRAINT DF_WebsiteToolAiUsage_In DEFAULT (0),
        OutputTokens int NOT NULL CONSTRAINT DF_WebsiteToolAiUsage_Out DEFAULT (0),
        CostUsd decimal(12,6) NOT NULL CONSTRAINT DF_WebsiteToolAiUsage_Cost DEFAULT (0),
        DurationMs int NOT NULL CONSTRAINT DF_WebsiteToolAiUsage_Ms DEFAULT (0),
        Error nvarchar(400) NULL
    );
    CREATE INDEX IX_WebsiteToolAiUsage_CreatedAt ON dbo.WebsiteToolAiUsage(CreatedAt) INCLUDE (Outcome);
    CREATE INDEX IX_WebsiteToolAiUsage_Device ON dbo.WebsiteToolAiUsage(DeviceId, CreatedAt);
    CREATE INDEX IX_WebsiteToolAiUsage_Local ON dbo.WebsiteToolAiUsage(LocalId, CreatedAt) WHERE LocalId IS NOT NULL;
    CREATE INDEX IX_WebsiteToolAiUsage_Fp ON dbo.WebsiteToolAiUsage(FingerprintHash, CreatedAt) WHERE FingerprintHash IS NOT NULL;
    CREATE INDEX IX_WebsiteToolAiUsage_Ip ON dbo.WebsiteToolAiUsage(IpHash, CreatedAt) WHERE IpHash IS NOT NULL;
    PRINT N'dbo.WebsiteToolAiUsage created';
END ELSE PRINT N'dbo.WebsiteToolAiUsage exists';
COMMIT;
PRINT N'109-website-tax-assistant.sql: OK';
