-- CUSTOMER-PORTAL-FOUNDATION - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/090-product-sale-page.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
PRINT N'=== PRODUCT SALE PAGE VERIFY ===';
IF COL_LENGTH(N'dbo.CustomerProducts', N'SaleToken') IS NULL AND COL_LENGTH(N'dbo.Customers', N'UnlimitedTransactions') IS NULL AND COL_LENGTH(N'dbo.CustomerProducts', N'Description') IS NULL
BEGIN
    PRINT N'VERIFY_STATUS=NOT_APPLIED';
    RETURN;
END
DECLARE @fail int = 0;
IF COL_LENGTH(N'dbo.CustomerProducts', N'Description') = 4000 PRINT N'PASS: Products.Description'; ELSE BEGIN PRINT N'FAIL: Products.Description'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.CustomerProducts', N'SaleToken') = 40 PRINT N'PASS: Products.SaleToken'; ELSE BEGIN PRINT N'FAIL: Products.SaleToken'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.Customers', N'UnlimitedTransactions') IS NOT NULL PRINT N'PASS: Customers.UnlimitedTransactions'; ELSE BEGIN PRINT N'FAIL: Customers.UnlimitedTransactions'; SET @fail += 1; END
IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.CustomerProducts') AND name = N'UX_CustomerProducts_SaleToken' AND is_unique = 1)
    PRINT N'PASS: UX_CustomerProducts_SaleToken'; ELSE BEGIN PRINT N'FAIL: UX_CustomerProducts_SaleToken'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
