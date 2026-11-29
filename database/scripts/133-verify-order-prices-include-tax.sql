-- CUSTOMER-PORTAL-FOUNDATION - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/073-order-prices-include-tax.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
PRINT N'=== ORDER PRICES INCLUDE TAX VERIFY ===';
DECLARE @s bit = CASE WHEN COL_LENGTH(N'dbo.CustomerPaymentSettings', N'PricesIncludeTaxDefault') IS NULL THEN 0 ELSE 1 END,
        @o bit = CASE WHEN COL_LENGTH(N'dbo.CustomerOrders', N'PricesIncludeTax') IS NULL THEN 0 ELSE 1 END;
IF @s = 0 AND @o = 0
BEGIN
    PRINT N'INFO: neither column exists';
    PRINT N'VERIFY_STATUS=NOT_APPLIED';
    RETURN;
END
DECLARE @fail int = 0;
IF @s = 1 AND EXISTS (SELECT 1 FROM sys.columns c JOIN sys.default_constraints d ON d.object_id = c.default_object_id
        WHERE c.object_id = OBJECT_ID(N'dbo.CustomerPaymentSettings') AND c.name = N'PricesIncludeTaxDefault' AND c.is_nullable = 0 AND d.name = N'DF_CPS_PricesIncludeTax')
    PRINT N'PASS: CustomerPaymentSettings.PricesIncludeTaxDefault bit NOT NULL default 0'; ELSE BEGIN PRINT N'FAIL: PricesIncludeTaxDefault missing or wrong'; SET @fail += 1; END
IF @o = 1 AND EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.CustomerOrders') AND name = N'PricesIncludeTax' AND is_nullable = 1)
    PRINT N'PASS: CustomerOrders.PricesIncludeTax bit NULL'; ELSE BEGIN PRINT N'FAIL: CustomerOrders.PricesIncludeTax missing or wrong'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
