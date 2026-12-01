-- CUSTOMER-PORTAL-FOUNDATION - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/081-product-price-includes-tax.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
PRINT N'=== PRODUCT PRICE INCLUDES TAX VERIFY ===';
IF COL_LENGTH(N'dbo.CustomerProducts', N'PriceIncludesTax') IS NULL
BEGIN
    PRINT N'INFO: dbo.CustomerProducts.PriceIncludesTax does not exist';
    PRINT N'VERIFY_STATUS=NOT_APPLIED';
    RETURN;
END
DECLARE @fail int = 0;
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.CustomerProducts') AND name = N'PriceIncludesTax' AND is_nullable = 0)
    PRINT N'PASS: column NOT NULL'; ELSE BEGIN PRINT N'FAIL: column nullable'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.DF_CustomerProducts_PriceIncludesTax', N'D') IS NOT NULL
    PRINT N'PASS: default'; ELSE BEGIN PRINT N'FAIL: default missing'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
