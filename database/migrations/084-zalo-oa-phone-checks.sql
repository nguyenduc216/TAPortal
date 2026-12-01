-- ZALO-MINI-APP - Zalo OA phone check (operator 2026-12-01): a Zalo user links a phone to T.A's OA by sending the phone in the
-- chat and then the OTP that Zalo (ZNS) delivered to that phone; Zalo's "share info" form lets anyone type any number.
--   dbo.ZaloOaPhoneChecks: one row per code sent (hash only), its expiry and the wrong tries.
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 083.
-- Creates one new table; no existing object or row changes. Idempotent.
-- Verify: database/scripts/155-verify-zalo-oa-phone-checks.sql. Rollback: database/scripts/156-rollback-zalo-oa-phone-checks.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.ZaloOaUsers', N'U') IS NULL
 THROW 51001, 'Precondition failed: dbo.ZaloOaUsers missing (migration 083); no changes executed', 1;
IF OBJECT_ID(N'dbo.ZaloOaPhoneChecks', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ZaloOaPhoneChecks (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_ZaloOaPhoneChecks PRIMARY KEY,
        UserId varchar(40) NOT NULL,
        Phone varchar(20) NOT NULL,
        CodeHash char(64) NOT NULL,
        CreatedAt datetime2(3) NOT NULL CONSTRAINT DF_ZaloOaPhoneChecks_CreatedAt DEFAULT SYSUTCDATETIME(),
        ExpiresAt datetime2(3) NOT NULL,
        Attempts int NOT NULL CONSTRAINT DF_ZaloOaPhoneChecks_Attempts DEFAULT 0,
        VerifiedAt datetime2(3) NULL
    );
    CREATE INDEX IX_ZaloOaPhoneChecks_User ON dbo.ZaloOaPhoneChecks(UserId, CreatedAt);
    CREATE INDEX IX_ZaloOaPhoneChecks_Phone ON dbo.ZaloOaPhoneChecks(Phone, CreatedAt);
    PRINT N'dbo.ZaloOaPhoneChecks created';
END ELSE PRINT N'dbo.ZaloOaPhoneChecks exists';
COMMIT;
PRINT N'084-zalo-oa-phone-checks.sql: OK';
