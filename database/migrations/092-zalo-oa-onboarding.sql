-- CUSTOMER-PORTAL-FOUNDATION - self-serve onboarding through T.A's Zalo OA (operator 2026-12-03). Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261202T212236Z-F0D69D.
--   dbo.ZaloOaInvites            a link the OA sends after the phone is verified (step 2): it carries that verified phone to
--                                 the sign-up page and to a product's sale page, for 7 days.
--   dbo.CustomerProducts.ShowOnZaloOa  products of the companies sharing the system OA listed as choices in step 2.
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 090 (091 reserved).
-- Creates one table and one defaulted column; no existing row changes. Idempotent.
-- Verify: database/scripts/171-verify-zalo-oa-onboarding.sql. Rollback: database/scripts/172-rollback-zalo-oa-onboarding.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
-- Equivalent required positive guard: DB_NAME() = 'TAPortalSys'. No USE statement.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.CustomerProducts', N'U') IS NULL
 THROW 51001, 'Precondition failed: dbo.CustomerProducts missing; no changes executed', 1;
IF OBJECT_ID(N'dbo.ZaloOaInvites', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ZaloOaInvites (
        Token varchar(40) NOT NULL CONSTRAINT PK_ZaloOaInvites PRIMARY KEY,
        Phone varchar(20) NOT NULL,
        ZaloUserId varchar(40) NULL,
        CreatedAt datetime2(3) NOT NULL CONSTRAINT DF_ZaloOaInvites_CreatedAt DEFAULT SYSUTCDATETIME(),
        ExpiresAt datetime2(3) NOT NULL
    );
    CREATE INDEX IX_ZaloOaInvites_Phone ON dbo.ZaloOaInvites(Phone, ExpiresAt);
    PRINT N'dbo.ZaloOaInvites created';
END
IF COL_LENGTH(N'dbo.CustomerProducts', N'ShowOnZaloOa') IS NULL
    ALTER TABLE dbo.CustomerProducts ADD ShowOnZaloOa bit NOT NULL CONSTRAINT DF_CustomerProducts_ShowOnZaloOa DEFAULT 0;
COMMIT;
PRINT N'092-zalo-oa-onboarding.sql: OK';
