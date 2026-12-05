-- CUSTOMER-PORTAL-FOUNDATION - Zalo OA chat on a company's own OA (operator 2026-12-05). Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261203T005354Z-CDED0B.
--   dbo.ZaloOaEvents.CustomerId   the company whose own OA received the event; NULL = T.A's SYSTEM OA (as before).
--   dbo.ZaloOaUsers.CustomerId    the company whose OA the Zalo user follows (Zalo user ids are per OA); NULL = SYSTEM OA.
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 104.
-- Adds two nullable columns and an index; no existing row changes (existing rows stay on the SYSTEM OA). Idempotent.
-- Verify: database/scripts/195-verify-zalo-oa-company.sql. Rollback: database/scripts/196-rollback-zalo-oa-company.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
-- Equivalent required positive guard: DB_NAME() = 'TAPortalSys'. No USE statement.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.ZaloOaEvents', N'U') IS NULL OR OBJECT_ID(N'dbo.ZaloOaUsers', N'U') IS NULL
 THROW 51001, 'Precondition failed: dbo.ZaloOaEvents / dbo.ZaloOaUsers (migration 083) missing; no changes executed', 1;

IF COL_LENGTH(N'dbo.ZaloOaEvents', N'CustomerId') IS NULL
BEGIN
    ALTER TABLE dbo.ZaloOaEvents ADD CustomerId uniqueidentifier NULL;
    PRINT N'dbo.ZaloOaEvents.CustomerId added';
END ELSE PRINT N'dbo.ZaloOaEvents.CustomerId exists';
IF COL_LENGTH(N'dbo.ZaloOaUsers', N'CustomerId') IS NULL
BEGIN
    ALTER TABLE dbo.ZaloOaUsers ADD CustomerId uniqueidentifier NULL;
    PRINT N'dbo.ZaloOaUsers.CustomerId added';
END ELSE PRINT N'dbo.ZaloOaUsers.CustomerId exists';
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ZaloOaUsers_Customer' AND object_id = OBJECT_ID(N'dbo.ZaloOaUsers'))
BEGIN
    EXEC (N'CREATE INDEX IX_ZaloOaUsers_Customer ON dbo.ZaloOaUsers(CustomerId, Phone)');
    PRINT N'IX_ZaloOaUsers_Customer created';
END
COMMIT;
PRINT N'105-zalo-oa-company.sql: OK';
