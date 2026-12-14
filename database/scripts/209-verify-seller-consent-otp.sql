-- SELLER-CONSENT-OTP - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/112-seller-consent-otp.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
IF OBJECT_ID(N'dbo.CustomerConsents', N'U') IS NULL
   AND NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_POC_Purpose' AND definition LIKE N'%SELLER_CONSENT%')
BEGIN PRINT N'VERIFY_STATUS=NOT_APPLIED'; RETURN; END
DECLARE @fail int = 0;
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_POC_Purpose' AND definition LIKE N'%SELLER_CONSENT%' AND definition LIKE N'%VERIFY_PHONE%' AND is_not_trusted = 0)
    PRINT N'PASS: CK_POC_Purpose allows VERIFY_PHONE and SELLER_CONSENT'; ELSE BEGIN PRINT N'FAIL: CK_POC_Purpose'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.CustomerConsents', N'U') IS NOT NULL PRINT N'PASS: CustomerConsents'; ELSE BEGIN PRINT N'FAIL: CustomerConsents'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.CustomerConsents', N'TextSha256') IS NOT NULL AND COL_LENGTH(N'dbo.CustomerConsents', N'ChallengeId') IS NOT NULL AND COL_LENGTH(N'dbo.CustomerConsents', N'ConfirmedAt') IS NOT NULL
    PRINT N'PASS: CustomerConsents columns'; ELSE BEGIN PRINT N'FAIL: CustomerConsents columns'; SET @fail += 1; END
IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.CustomerConsents') AND name = N'IX_CustomerConsents_Customer')
    PRINT N'PASS: IX_CustomerConsents_Customer'; ELSE BEGIN PRINT N'FAIL: IX_CustomerConsents_Customer'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
