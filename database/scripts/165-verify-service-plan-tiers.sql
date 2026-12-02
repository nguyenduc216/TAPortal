-- SERVICE-PACKAGES - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/089-service-plan-tiers.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
PRINT N'=== SERVICE PLAN TIERS VERIFY ===';
IF COL_LENGTH(N'dbo.ServicePackages', N'IsPlan') IS NULL
BEGIN
    PRINT N'INFO: dbo.ServicePackages.IsPlan does not exist';
    PRINT N'VERIFY_STATUS=NOT_APPLIED';
    RETURN;
END
DECLARE @fail int = 0;
IF COL_LENGTH(N'dbo.ServicePackages', N'IsPlan') IS NOT NULL PRINT N'PASS: ServicePackages.IsPlan'; ELSE BEGIN PRINT N'FAIL: ServicePackages.IsPlan'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.ServicePackages', N'ListPrice') IS NOT NULL PRINT N'PASS: ServicePackages.ListPrice'; ELSE BEGIN PRINT N'FAIL: ServicePackages.ListPrice'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.ServicePackages', N'MaxWorkspaces') IS NOT NULL PRINT N'PASS: ServicePackages.MaxWorkspaces'; ELSE BEGIN PRINT N'FAIL: ServicePackages.MaxWorkspaces'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.ServicePackages', N'MaxBankAccountsPerWorkspace') IS NOT NULL PRINT N'PASS: ServicePackages.MaxBankAccountsPerWorkspace'; ELSE BEGIN PRINT N'FAIL: ServicePackages.MaxBankAccountsPerWorkspace'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.ServicePackages', N'MaxUsers') IS NOT NULL PRINT N'PASS: ServicePackages.MaxUsers'; ELSE BEGIN PRINT N'FAIL: ServicePackages.MaxUsers'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.ServicePackages', N'CustomTemplates') IS NOT NULL PRINT N'PASS: ServicePackages.CustomTemplates'; ELSE BEGIN PRINT N'FAIL: ServicePackages.CustomTemplates'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.ServicePackages', N'HasWebhook') IS NOT NULL PRINT N'PASS: ServicePackages.HasWebhook'; ELSE BEGIN PRINT N'FAIL: ServicePackages.HasWebhook'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.ServicePackages', N'HasApi') IS NOT NULL PRINT N'PASS: ServicePackages.HasApi'; ELSE BEGIN PRINT N'FAIL: ServicePackages.HasApi'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.ServicePackages', N'OverageUnitPrice') IS NOT NULL PRINT N'PASS: ServicePackages.OverageUnitPrice'; ELSE BEGIN PRINT N'FAIL: ServicePackages.OverageUnitPrice'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.ServicePackagePurchases', N'IsPlan') IS NOT NULL PRINT N'PASS: ServicePackagePurchases.IsPlan'; ELSE BEGIN PRINT N'FAIL: ServicePackagePurchases.IsPlan'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.ServicePackagePurchases', N'ListPrice') IS NOT NULL PRINT N'PASS: ServicePackagePurchases.ListPrice'; ELSE BEGIN PRINT N'FAIL: ServicePackagePurchases.ListPrice'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.ServicePackagePurchases', N'MaxWorkspaces') IS NOT NULL PRINT N'PASS: ServicePackagePurchases.MaxWorkspaces'; ELSE BEGIN PRINT N'FAIL: ServicePackagePurchases.MaxWorkspaces'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.ServicePackagePurchases', N'MaxBankAccountsPerWorkspace') IS NOT NULL PRINT N'PASS: ServicePackagePurchases.MaxBankAccountsPerWorkspace'; ELSE BEGIN PRINT N'FAIL: ServicePackagePurchases.MaxBankAccountsPerWorkspace'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.ServicePackagePurchases', N'MaxUsers') IS NOT NULL PRINT N'PASS: ServicePackagePurchases.MaxUsers'; ELSE BEGIN PRINT N'FAIL: ServicePackagePurchases.MaxUsers'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.ServicePackagePurchases', N'CustomTemplates') IS NOT NULL PRINT N'PASS: ServicePackagePurchases.CustomTemplates'; ELSE BEGIN PRINT N'FAIL: ServicePackagePurchases.CustomTemplates'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.ServicePackagePurchases', N'HasWebhook') IS NOT NULL PRINT N'PASS: ServicePackagePurchases.HasWebhook'; ELSE BEGIN PRINT N'FAIL: ServicePackagePurchases.HasWebhook'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.ServicePackagePurchases', N'HasApi') IS NOT NULL PRINT N'PASS: ServicePackagePurchases.HasApi'; ELSE BEGIN PRINT N'FAIL: ServicePackagePurchases.HasApi'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.ServicePackagePurchases', N'OverageUnitPrice') IS NOT NULL PRINT N'PASS: ServicePackagePurchases.OverageUnitPrice'; ELSE BEGIN PRINT N'FAIL: ServicePackagePurchases.OverageUnitPrice'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
