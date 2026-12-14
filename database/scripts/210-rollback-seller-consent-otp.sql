-- SELLER-CONSENT-OTP - ROLLBACK of migrations/112-seller-consent-otp.sql.
-- Drops dbo.CustomerConsents (the confirmations are lost: export them first if any exist), removes SELLER_CONSENT codes and
-- narrows CK_POC_Purpose back to VERIFY_PHONE. Deploy the previous applications first: the current ones use them.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.CustomerConsents', N'U') IS NOT NULL DROP TABLE dbo.CustomerConsents;
DELETE dbo.PhoneOtpChallenges WHERE Purpose = 'SELLER_CONSENT';
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_POC_Purpose') ALTER TABLE dbo.PhoneOtpChallenges DROP CONSTRAINT CK_POC_Purpose;
ALTER TABLE dbo.PhoneOtpChallenges WITH CHECK ADD CONSTRAINT CK_POC_Purpose CHECK (Purpose IN ('VERIFY_PHONE'));
COMMIT;
PRINT N'210-rollback-seller-consent-otp.sql: OK';
