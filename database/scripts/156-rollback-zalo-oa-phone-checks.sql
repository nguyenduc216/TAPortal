-- ZALO-MINI-APP - ROLLBACK of migrations/084-zalo-oa-phone-checks.sql.
-- Drops dbo.ZaloOaPhoneChecks (pending and past OTP checks of Zalo OA users; codes are stored as hashes only).
-- Deploy the previous TAPortal.Webhooks first: the current one writes this table.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.ZaloOaPhoneChecks', N'U') IS NOT NULL DROP TABLE dbo.ZaloOaPhoneChecks;
COMMIT;
PRINT N'156-rollback-zalo-oa-phone-checks.sql: OK';
