-- CUSTOMER-PORTAL-FOUNDATION - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/077-bank-standees.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
PRINT N'=== BANK STANDEES VERIFY ===';
IF OBJECT_ID(N'dbo.CustomerBankStandees', N'U') IS NULL
BEGIN
    PRINT N'INFO: dbo.CustomerBankStandees does not exist';
    PRINT N'VERIFY_STATUS=NOT_APPLIED';
    RETURN;
END
DECLARE @fail int = 0;
IF COL_LENGTH(N'dbo.CustomerBankStandees', N'DisplayName') IS NOT NULL AND COL_LENGTH(N'dbo.CustomerBankStandees', N'Address') IS NOT NULL
        AND COL_LENGTH(N'dbo.CustomerBankStandees', N'Hotline') IS NOT NULL AND COL_LENGTH(N'dbo.CustomerBankStandees', N'Tagline') IS NOT NULL
        AND COL_LENGTH(N'dbo.CustomerBankStandees', N'AccentColor') IS NOT NULL AND COL_LENGTH(N'dbo.CustomerBankStandees', N'BackgroundColor') IS NOT NULL
        AND COL_LENGTH(N'dbo.CustomerBankStandees', N'BannerData') IS NOT NULL AND COL_LENGTH(N'dbo.CustomerBankStandees', N'BannerUpdatedAt') IS NOT NULL
    PRINT N'PASS: columns'; ELSE BEGIN PRINT N'FAIL: columns missing'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.PK_CustomerBankStandees', N'PK') IS NOT NULL
    PRINT N'PASS: primary key'; ELSE BEGIN PRINT N'FAIL: primary key missing'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.FK_CBSTD_Customer', N'F') IS NOT NULL AND OBJECT_ID(N'dbo.FK_CBSTD_BankAccount', N'F') IS NOT NULL
    PRINT N'PASS: foreign keys'; ELSE BEGIN PRINT N'FAIL: foreign keys missing'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.CK_CBSTD_Colors', N'C') IS NOT NULL
    PRINT N'PASS: colour check'; ELSE BEGIN PRINT N'FAIL: CK_CBSTD_Colors missing'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
