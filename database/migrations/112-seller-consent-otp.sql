-- SELLER-CONSENT-OTP - the seller confirms important authorisations with a Zalo OTP (operator 2026-12-14). Change SELLER-CONSENT-OTP-CHG-20261214T154532Z-4E7B41.
--   dbo.PhoneOtpChallenges.Purpose  also SELLER_CONSENT (a code that confirms the documents below, not the phone).
--   dbo.CustomerConsents            one row per document confirmed: company, user, document kind and version, SHA-256 of the
--                                   text shown, the phone the code went to, the OTP challenge, confirmation time (UTC), IP, browser.
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 111.
-- Widens one CHECK constraint and adds one new table; no existing row changes. Idempotent.
-- Verify: database/scripts/209-verify-seller-consent-otp.sql. Rollback: database/scripts/210-rollback-seller-consent-otp.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
-- Equivalent required positive guard: DB_NAME() = 'TAPortalSys'. No USE statement.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.PhoneOtpChallenges', N'U') IS NULL OR OBJECT_ID(N'dbo.Customers', N'U') IS NULL OR OBJECT_ID(N'dbo.Users', N'U') IS NULL
 THROW 51001, 'Precondition failed: dbo.PhoneOtpChallenges, dbo.Customers or dbo.Users missing; no changes executed', 1;
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_POC_Purpose' AND definition NOT LIKE N'%SELLER_CONSENT%')
BEGIN
    ALTER TABLE dbo.PhoneOtpChallenges DROP CONSTRAINT CK_POC_Purpose;
    PRINT N'CK_POC_Purpose dropped';
END
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_POC_Purpose')
BEGIN
    ALTER TABLE dbo.PhoneOtpChallenges WITH CHECK ADD CONSTRAINT CK_POC_Purpose CHECK (Purpose IN ('VERIFY_PHONE','SELLER_CONSENT'));
    PRINT N'CK_POC_Purpose allows SELLER_CONSENT';
END ELSE PRINT N'CK_POC_Purpose already allows SELLER_CONSENT';
IF OBJECT_ID(N'dbo.CustomerConsents', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.CustomerConsents (
        Id uniqueidentifier NOT NULL CONSTRAINT PK_CustomerConsents PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
        CustomerId uniqueidentifier NOT NULL,
        UserId uniqueidentifier NOT NULL,
        Kind varchar(30) NOT NULL,
        Version varchar(20) NOT NULL,
        TextSha256 char(64) NOT NULL,
        Phone varchar(15) NOT NULL,
        ChallengeId uniqueidentifier NOT NULL,
        ConfirmedAt datetime2(3) NOT NULL CONSTRAINT DF_CustomerConsents_ConfirmedAt DEFAULT SYSUTCDATETIME(),
        Ip varchar(45) NULL,
        UserAgent nvarchar(300) NULL,
        CONSTRAINT FK_CustomerConsents_Customer FOREIGN KEY (CustomerId) REFERENCES dbo.Customers(Id),
        CONSTRAINT FK_CustomerConsents_User FOREIGN KEY (UserId) REFERENCES dbo.Users(Id)
    );
    CREATE INDEX IX_CustomerConsents_Customer ON dbo.CustomerConsents(CustomerId, Kind, ConfirmedAt);
    PRINT N'dbo.CustomerConsents created';
END ELSE PRINT N'dbo.CustomerConsents exists';
COMMIT;
PRINT N'112-seller-consent-otp.sql: OK';
