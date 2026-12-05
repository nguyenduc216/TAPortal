-- CUSTOMER-PORTAL-FOUNDATION - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/104-product-groups.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
IF COL_LENGTH(N'dbo.CustomerProducts', N'GroupName') IS NULL AND COL_LENGTH(N'dbo.CustomerProducts', N'StoreSort') IS NULL
BEGIN PRINT N'VERIFY_STATUS=NOT_APPLIED'; RETURN; END
DECLARE @fail int = 0;
IF COL_LENGTH(N'dbo.CustomerProducts', N'GroupName') IS NOT NULL PRINT N'PASS: CustomerProducts.GroupName'; ELSE BEGIN PRINT N'FAIL: CustomerProducts.GroupName'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.CustomerProducts', N'StoreSort') IS NOT NULL PRINT N'PASS: CustomerProducts.StoreSort'; ELSE BEGIN PRINT N'FAIL: CustomerProducts.StoreSort'; SET @fail += 1; END
IF OBJECT_ID(N'DF_CustomerProducts_StoreSort', N'D') IS NOT NULL PRINT N'PASS: DF_CustomerProducts_StoreSort'; ELSE BEGIN PRINT N'FAIL: DF_CustomerProducts_StoreSort'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
