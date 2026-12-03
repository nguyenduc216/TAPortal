-- CUSTOMER-PORTAL-FOUNDATION - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/097-package-sale-activations.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
IF COL_LENGTH(N'dbo.CustomerProducts', N'ServicePackageId') IS NULL AND OBJECT_ID(N'dbo.PackageSaleActivations', N'U') IS NULL
BEGIN PRINT N'VERIFY_STATUS=NOT_APPLIED'; RETURN; END
DECLARE @fail int = 0;
IF COL_LENGTH(N'dbo.CustomerProducts', N'ServicePackageId') IS NOT NULL PRINT N'PASS: Products.ServicePackageId'; ELSE BEGIN PRINT N'FAIL: Products.ServicePackageId'; SET @fail += 1; END
IF OBJECT_ID(N'FK_CustomerProducts_ServicePackage', N'F') IS NOT NULL PRINT N'PASS: FK_CustomerProducts_ServicePackage'; ELSE BEGIN PRINT N'FAIL: FK_CustomerProducts_ServicePackage'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.PackageSaleActivations', N'U') IS NOT NULL PRINT N'PASS: dbo.PackageSaleActivations'; ELSE BEGIN PRINT N'FAIL: dbo.PackageSaleActivations'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.PackageSaleActivations', N'Purchases') IS NOT NULL PRINT N'PASS: PackageSaleActivations.Purchases'; ELSE BEGIN PRINT N'FAIL: PackageSaleActivations.Purchases'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
