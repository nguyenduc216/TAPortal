-- CUSTOMER-PORTAL-FOUNDATION - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/094-product-sale-page-switch.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
IF COL_LENGTH(N'dbo.CustomerProducts', N'SalePageOn') IS NULL
BEGIN PRINT N'VERIFY_STATUS=NOT_APPLIED'; RETURN; END
DECLARE @fail int = 0;
IF OBJECT_ID(N'DF_CustomerProducts_SalePageOn', N'D') IS NOT NULL PRINT N'PASS: DF_CustomerProducts_SalePageOn'; ELSE BEGIN PRINT N'FAIL: DF_CustomerProducts_SalePageOn'; SET @fail += 1; END
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.CustomerProducts') AND name = N'SalePageOn' AND is_nullable = 0)
    PRINT N'PASS: Products.SalePageOn NOT NULL'; ELSE BEGIN PRINT N'FAIL: Products.SalePageOn NOT NULL'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
