-- SERVICE-PACKAGES - service plan tiers (operator 2026-12-02/03): a package can be a plan ("Cơ bản", "Tiêu chuẩn",
-- "Doanh nghiệp") with a list price and limits (workspaces, bank accounts per workspace, users, own payment-request
-- templates, webhook, API, overage price per transaction). A purchase snapshots the same columns. Change
-- SERVICE-PACKAGES-CHG-20261202T185628Z-82D267.
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 088.
-- Adds nullable or defaulted columns only; no existing row changes. Idempotent.
-- Verify: database/scripts/165-verify-service-plan-tiers.sql. Rollback: database/scripts/166-rollback-service-plan-tiers.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
-- Equivalent required positive guard: DB_NAME() = 'TAPortalSys'. No USE statement.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.ServicePackages', N'U') IS NULL OR OBJECT_ID(N'dbo.ServicePackagePurchases', N'U') IS NULL
 THROW 51001, 'Precondition failed: migration 018 tables missing; no changes executed', 1;
IF COL_LENGTH(N'dbo.ServicePackages', N'IsPlan') IS NULL BEGIN ALTER TABLE dbo.ServicePackages ADD IsPlan bit NOT NULL CONSTRAINT DF_SP_IsPlan DEFAULT 0; PRINT N'dbo.ServicePackages.IsPlan added'; END ELSE PRINT N'dbo.ServicePackages.IsPlan exists';
IF COL_LENGTH(N'dbo.ServicePackages', N'ListPrice') IS NULL BEGIN ALTER TABLE dbo.ServicePackages ADD ListPrice decimal(18,0) NULL; PRINT N'dbo.ServicePackages.ListPrice added'; END ELSE PRINT N'dbo.ServicePackages.ListPrice exists';
IF COL_LENGTH(N'dbo.ServicePackages', N'MaxWorkspaces') IS NULL BEGIN ALTER TABLE dbo.ServicePackages ADD MaxWorkspaces int NULL; PRINT N'dbo.ServicePackages.MaxWorkspaces added'; END ELSE PRINT N'dbo.ServicePackages.MaxWorkspaces exists';
IF COL_LENGTH(N'dbo.ServicePackages', N'MaxBankAccountsPerWorkspace') IS NULL BEGIN ALTER TABLE dbo.ServicePackages ADD MaxBankAccountsPerWorkspace int NULL; PRINT N'dbo.ServicePackages.MaxBankAccountsPerWorkspace added'; END ELSE PRINT N'dbo.ServicePackages.MaxBankAccountsPerWorkspace exists';
IF COL_LENGTH(N'dbo.ServicePackages', N'MaxUsers') IS NULL BEGIN ALTER TABLE dbo.ServicePackages ADD MaxUsers int NULL; PRINT N'dbo.ServicePackages.MaxUsers added'; END ELSE PRINT N'dbo.ServicePackages.MaxUsers exists';
IF COL_LENGTH(N'dbo.ServicePackages', N'CustomTemplates') IS NULL BEGIN ALTER TABLE dbo.ServicePackages ADD CustomTemplates int NULL; PRINT N'dbo.ServicePackages.CustomTemplates added'; END ELSE PRINT N'dbo.ServicePackages.CustomTemplates exists';
IF COL_LENGTH(N'dbo.ServicePackages', N'HasWebhook') IS NULL BEGIN ALTER TABLE dbo.ServicePackages ADD HasWebhook bit NOT NULL CONSTRAINT DF_SP_HasWebhook DEFAULT 0; PRINT N'dbo.ServicePackages.HasWebhook added'; END ELSE PRINT N'dbo.ServicePackages.HasWebhook exists';
IF COL_LENGTH(N'dbo.ServicePackages', N'HasApi') IS NULL BEGIN ALTER TABLE dbo.ServicePackages ADD HasApi bit NOT NULL CONSTRAINT DF_SP_HasApi DEFAULT 0; PRINT N'dbo.ServicePackages.HasApi added'; END ELSE PRINT N'dbo.ServicePackages.HasApi exists';
IF COL_LENGTH(N'dbo.ServicePackages', N'OverageUnitPrice') IS NULL BEGIN ALTER TABLE dbo.ServicePackages ADD OverageUnitPrice decimal(18,0) NULL; PRINT N'dbo.ServicePackages.OverageUnitPrice added'; END ELSE PRINT N'dbo.ServicePackages.OverageUnitPrice exists';
IF COL_LENGTH(N'dbo.ServicePackagePurchases', N'IsPlan') IS NULL BEGIN ALTER TABLE dbo.ServicePackagePurchases ADD IsPlan bit NOT NULL CONSTRAINT DF_SPP_IsPlan DEFAULT 0; PRINT N'dbo.ServicePackagePurchases.IsPlan added'; END ELSE PRINT N'dbo.ServicePackagePurchases.IsPlan exists';
IF COL_LENGTH(N'dbo.ServicePackagePurchases', N'ListPrice') IS NULL BEGIN ALTER TABLE dbo.ServicePackagePurchases ADD ListPrice decimal(18,0) NULL; PRINT N'dbo.ServicePackagePurchases.ListPrice added'; END ELSE PRINT N'dbo.ServicePackagePurchases.ListPrice exists';
IF COL_LENGTH(N'dbo.ServicePackagePurchases', N'MaxWorkspaces') IS NULL BEGIN ALTER TABLE dbo.ServicePackagePurchases ADD MaxWorkspaces int NULL; PRINT N'dbo.ServicePackagePurchases.MaxWorkspaces added'; END ELSE PRINT N'dbo.ServicePackagePurchases.MaxWorkspaces exists';
IF COL_LENGTH(N'dbo.ServicePackagePurchases', N'MaxBankAccountsPerWorkspace') IS NULL BEGIN ALTER TABLE dbo.ServicePackagePurchases ADD MaxBankAccountsPerWorkspace int NULL; PRINT N'dbo.ServicePackagePurchases.MaxBankAccountsPerWorkspace added'; END ELSE PRINT N'dbo.ServicePackagePurchases.MaxBankAccountsPerWorkspace exists';
IF COL_LENGTH(N'dbo.ServicePackagePurchases', N'MaxUsers') IS NULL BEGIN ALTER TABLE dbo.ServicePackagePurchases ADD MaxUsers int NULL; PRINT N'dbo.ServicePackagePurchases.MaxUsers added'; END ELSE PRINT N'dbo.ServicePackagePurchases.MaxUsers exists';
IF COL_LENGTH(N'dbo.ServicePackagePurchases', N'CustomTemplates') IS NULL BEGIN ALTER TABLE dbo.ServicePackagePurchases ADD CustomTemplates int NULL; PRINT N'dbo.ServicePackagePurchases.CustomTemplates added'; END ELSE PRINT N'dbo.ServicePackagePurchases.CustomTemplates exists';
IF COL_LENGTH(N'dbo.ServicePackagePurchases', N'HasWebhook') IS NULL BEGIN ALTER TABLE dbo.ServicePackagePurchases ADD HasWebhook bit NOT NULL CONSTRAINT DF_SPP_HasWebhook DEFAULT 0; PRINT N'dbo.ServicePackagePurchases.HasWebhook added'; END ELSE PRINT N'dbo.ServicePackagePurchases.HasWebhook exists';
IF COL_LENGTH(N'dbo.ServicePackagePurchases', N'HasApi') IS NULL BEGIN ALTER TABLE dbo.ServicePackagePurchases ADD HasApi bit NOT NULL CONSTRAINT DF_SPP_HasApi DEFAULT 0; PRINT N'dbo.ServicePackagePurchases.HasApi added'; END ELSE PRINT N'dbo.ServicePackagePurchases.HasApi exists';
IF COL_LENGTH(N'dbo.ServicePackagePurchases', N'OverageUnitPrice') IS NULL BEGIN ALTER TABLE dbo.ServicePackagePurchases ADD OverageUnitPrice decimal(18,0) NULL; PRINT N'dbo.ServicePackagePurchases.OverageUnitPrice added'; END ELSE PRINT N'dbo.ServicePackagePurchases.OverageUnitPrice exists';
COMMIT;
PRINT N'089-service-plan-tiers.sql: OK';
