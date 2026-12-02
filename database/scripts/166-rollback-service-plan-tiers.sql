-- SERVICE-PACKAGES - ROLLBACK of migrations/089-service-plan-tiers.sql.
-- Drops the plan-tier columns of dbo.ServicePackages and dbo.ServicePackagePurchases (and their default constraints).
-- The applications read these columns, so deploy the previous build before running this.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.DF_SP_IsPlan', N'D') IS NOT NULL ALTER TABLE dbo.ServicePackages DROP CONSTRAINT DF_SP_IsPlan;
IF COL_LENGTH(N'dbo.ServicePackages', N'IsPlan') IS NOT NULL ALTER TABLE dbo.ServicePackages DROP COLUMN IsPlan;
IF COL_LENGTH(N'dbo.ServicePackages', N'ListPrice') IS NOT NULL ALTER TABLE dbo.ServicePackages DROP COLUMN ListPrice;
IF COL_LENGTH(N'dbo.ServicePackages', N'MaxWorkspaces') IS NOT NULL ALTER TABLE dbo.ServicePackages DROP COLUMN MaxWorkspaces;
IF COL_LENGTH(N'dbo.ServicePackages', N'MaxBankAccountsPerWorkspace') IS NOT NULL ALTER TABLE dbo.ServicePackages DROP COLUMN MaxBankAccountsPerWorkspace;
IF COL_LENGTH(N'dbo.ServicePackages', N'MaxUsers') IS NOT NULL ALTER TABLE dbo.ServicePackages DROP COLUMN MaxUsers;
IF COL_LENGTH(N'dbo.ServicePackages', N'CustomTemplates') IS NOT NULL ALTER TABLE dbo.ServicePackages DROP COLUMN CustomTemplates;
IF OBJECT_ID(N'dbo.DF_SP_HasWebhook', N'D') IS NOT NULL ALTER TABLE dbo.ServicePackages DROP CONSTRAINT DF_SP_HasWebhook;
IF COL_LENGTH(N'dbo.ServicePackages', N'HasWebhook') IS NOT NULL ALTER TABLE dbo.ServicePackages DROP COLUMN HasWebhook;
IF OBJECT_ID(N'dbo.DF_SP_HasApi', N'D') IS NOT NULL ALTER TABLE dbo.ServicePackages DROP CONSTRAINT DF_SP_HasApi;
IF COL_LENGTH(N'dbo.ServicePackages', N'HasApi') IS NOT NULL ALTER TABLE dbo.ServicePackages DROP COLUMN HasApi;
IF COL_LENGTH(N'dbo.ServicePackages', N'OverageUnitPrice') IS NOT NULL ALTER TABLE dbo.ServicePackages DROP COLUMN OverageUnitPrice;
IF OBJECT_ID(N'dbo.DF_SPP_IsPlan', N'D') IS NOT NULL ALTER TABLE dbo.ServicePackagePurchases DROP CONSTRAINT DF_SPP_IsPlan;
IF COL_LENGTH(N'dbo.ServicePackagePurchases', N'IsPlan') IS NOT NULL ALTER TABLE dbo.ServicePackagePurchases DROP COLUMN IsPlan;
IF COL_LENGTH(N'dbo.ServicePackagePurchases', N'ListPrice') IS NOT NULL ALTER TABLE dbo.ServicePackagePurchases DROP COLUMN ListPrice;
IF COL_LENGTH(N'dbo.ServicePackagePurchases', N'MaxWorkspaces') IS NOT NULL ALTER TABLE dbo.ServicePackagePurchases DROP COLUMN MaxWorkspaces;
IF COL_LENGTH(N'dbo.ServicePackagePurchases', N'MaxBankAccountsPerWorkspace') IS NOT NULL ALTER TABLE dbo.ServicePackagePurchases DROP COLUMN MaxBankAccountsPerWorkspace;
IF COL_LENGTH(N'dbo.ServicePackagePurchases', N'MaxUsers') IS NOT NULL ALTER TABLE dbo.ServicePackagePurchases DROP COLUMN MaxUsers;
IF COL_LENGTH(N'dbo.ServicePackagePurchases', N'CustomTemplates') IS NOT NULL ALTER TABLE dbo.ServicePackagePurchases DROP COLUMN CustomTemplates;
IF OBJECT_ID(N'dbo.DF_SPP_HasWebhook', N'D') IS NOT NULL ALTER TABLE dbo.ServicePackagePurchases DROP CONSTRAINT DF_SPP_HasWebhook;
IF COL_LENGTH(N'dbo.ServicePackagePurchases', N'HasWebhook') IS NOT NULL ALTER TABLE dbo.ServicePackagePurchases DROP COLUMN HasWebhook;
IF OBJECT_ID(N'dbo.DF_SPP_HasApi', N'D') IS NOT NULL ALTER TABLE dbo.ServicePackagePurchases DROP CONSTRAINT DF_SPP_HasApi;
IF COL_LENGTH(N'dbo.ServicePackagePurchases', N'HasApi') IS NOT NULL ALTER TABLE dbo.ServicePackagePurchases DROP COLUMN HasApi;
IF COL_LENGTH(N'dbo.ServicePackagePurchases', N'OverageUnitPrice') IS NOT NULL ALTER TABLE dbo.ServicePackagePurchases DROP COLUMN OverageUnitPrice;
COMMIT;
PRINT N'166-rollback-service-plan-tiers.sql: OK';
