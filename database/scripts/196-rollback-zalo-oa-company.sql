-- CUSTOMER-PORTAL-FOUNDATION - ROLLBACK of migrations/105-zalo-oa-company.sql.
-- Drops dbo.ZaloOaEvents.CustomerId, dbo.ZaloOaUsers.CustomerId and IX_ZaloOaUsers_Customer. Deploy the previous applications first: the current ones use them.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ZaloOaUsers_Customer' AND object_id = OBJECT_ID(N'dbo.ZaloOaUsers')) DROP INDEX IX_ZaloOaUsers_Customer ON dbo.ZaloOaUsers;
IF COL_LENGTH(N'dbo.ZaloOaUsers', N'CustomerId') IS NOT NULL ALTER TABLE dbo.ZaloOaUsers DROP COLUMN CustomerId;
IF COL_LENGTH(N'dbo.ZaloOaEvents', N'CustomerId') IS NOT NULL ALTER TABLE dbo.ZaloOaEvents DROP COLUMN CustomerId;
COMMIT;
PRINT N'196-rollback-zalo-oa-company.sql: OK';
