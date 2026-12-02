-- CUSTOMER-PORTAL-FOUNDATION - ROLLBACK of migrations/092-zalo-oa-onboarding.sql.
-- Drops the OA invite links and the product flag. Deploy the previous applications first: the current ones use them.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.ZaloOaInvites', N'U') IS NOT NULL DROP TABLE dbo.ZaloOaInvites;
IF OBJECT_ID(N'DF_CustomerProducts_ShowOnZaloOa', N'D') IS NOT NULL ALTER TABLE dbo.CustomerProducts DROP CONSTRAINT DF_CustomerProducts_ShowOnZaloOa;
IF COL_LENGTH(N'dbo.CustomerProducts', N'ShowOnZaloOa') IS NOT NULL ALTER TABLE dbo.CustomerProducts DROP COLUMN ShowOnZaloOa;
COMMIT;
PRINT N'172-rollback-zalo-oa-onboarding.sql: OK';
