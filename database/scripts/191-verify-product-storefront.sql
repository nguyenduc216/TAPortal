-- CUSTOMER-PORTAL-FOUNDATION - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/103-product-storefront.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
IF COL_LENGTH(N'dbo.CustomerProducts', N'ShowInStore') IS NULL AND COL_LENGTH(N'dbo.CustomerProducts', N'PromoPrice') IS NULL
   AND OBJECT_ID(N'dbo.CustomerProductImages', N'U') IS NULL AND OBJECT_ID(N'dbo.CustomerStorefronts', N'U') IS NULL
BEGIN PRINT N'VERIFY_STATUS=NOT_APPLIED'; RETURN; END
DECLARE @fail int = 0;
IF COL_LENGTH(N'dbo.CustomerProducts', N'ShowInStore') IS NOT NULL PRINT N'PASS: CustomerProducts.ShowInStore'; ELSE BEGIN PRINT N'FAIL: CustomerProducts.ShowInStore'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.CustomerProducts', N'PromoPrice') IS NOT NULL PRINT N'PASS: CustomerProducts.PromoPrice'; ELSE BEGIN PRINT N'FAIL: CustomerProducts.PromoPrice'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.CustomerProducts', N'PromoLabel') IS NOT NULL PRINT N'PASS: CustomerProducts.PromoLabel'; ELSE BEGIN PRINT N'FAIL: CustomerProducts.PromoLabel'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.CustomerProductImages', N'U') IS NOT NULL PRINT N'PASS: dbo.CustomerProductImages'; ELSE BEGIN PRINT N'FAIL: dbo.CustomerProductImages'; SET @fail += 1; END
IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.CustomerProductImages') AND name = N'IX_CPI_Product')
    PRINT N'PASS: IX_CPI_Product'; ELSE BEGIN PRINT N'FAIL: IX_CPI_Product'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.CustomerStorefronts', N'U') IS NOT NULL PRINT N'PASS: dbo.CustomerStorefronts'; ELSE BEGIN PRINT N'FAIL: dbo.CustomerStorefronts'; SET @fail += 1; END
IF OBJECT_ID(N'UX_CSF_Slug', N'UQ') IS NOT NULL PRINT N'PASS: UX_CSF_Slug'; ELSE BEGIN PRINT N'FAIL: UX_CSF_Slug'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
