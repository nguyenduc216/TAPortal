-- CUSTOMER-PORTAL-FOUNDATION - Standee per receiving account (operator 2026-11-30: "Trên mỗi tài khoản ... mở ra trang In standee":
-- banner image, logo as avatar like Facebook, company name / address / hotline, colours, the account's static QR and details).
--   dbo.CustomerBankStandees: one row per (company, bank account): the texts shown (NULL = from the company profile), the two
--   colours and the banner picture. No row = defaults. Removing a bank account keeps the row (the account row is kept too).
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 076.
-- New table only; no existing row is changed. Idempotent.
-- Verify: database/scripts/141-verify-bank-standees.sql. Rollback: database/scripts/142-rollback-bank-standees.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.Customers', N'U') IS NULL OR OBJECT_ID(N'dbo.CustomerBankAccounts', N'U') IS NULL
 THROW 51001, 'Precondition failed: dbo.Customers / dbo.CustomerBankAccounts missing; no changes executed', 1;
IF OBJECT_ID(N'dbo.CustomerBankStandees', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.CustomerBankStandees
    (
        CustomerId uniqueidentifier NOT NULL CONSTRAINT FK_CBSTD_Customer REFERENCES dbo.Customers(Id),
        BankAccountId uniqueidentifier NOT NULL CONSTRAINT FK_CBSTD_BankAccount REFERENCES dbo.CustomerBankAccounts(Id),
        DisplayName nvarchar(200) NULL,
        Address nvarchar(300) NULL,
        Hotline nvarchar(60) NULL,
        Tagline nvarchar(200) NULL,
        AccentColor char(7) NOT NULL CONSTRAINT DF_CBSTD_Accent DEFAULT '#1d4ed8',
        BackgroundColor char(7) NOT NULL CONSTRAINT DF_CBSTD_Background DEFAULT '#ffffff',
        BannerContentType varchar(20) NULL,
        BannerData varbinary(max) NULL,
        BannerUpdatedAt datetime2(3) NULL,
        UpdatedAt datetime2(3) NOT NULL CONSTRAINT DF_CBSTD_UpdatedAt DEFAULT SYSUTCDATETIME(),
        UpdatedBy uniqueidentifier NULL,
        CONSTRAINT PK_CustomerBankStandees PRIMARY KEY (CustomerId, BankAccountId),
        CONSTRAINT CK_CBSTD_Colors CHECK (AccentColor LIKE '#[0-9a-fA-F][0-9a-fA-F][0-9a-fA-F][0-9a-fA-F][0-9a-fA-F][0-9a-fA-F]'
            AND BackgroundColor LIKE '#[0-9a-fA-F][0-9a-fA-F][0-9a-fA-F][0-9a-fA-F][0-9a-fA-F][0-9a-fA-F]')
    );
    PRINT N'dbo.CustomerBankStandees created';
END ELSE PRINT N'dbo.CustomerBankStandees exists';
COMMIT;
PRINT N'077-bank-standees.sql: OK';
