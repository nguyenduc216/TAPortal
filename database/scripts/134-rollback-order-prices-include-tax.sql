-- CUSTOMER-PORTAL-FOUNDATION - ROLLBACK of migrations/073-order-prices-include-tax.sql.
-- Drops both columns. Orders keep their amounts and lines; only the record of how the prices were typed is lost.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.DF_CPS_PricesIncludeTax', N'D') IS NOT NULL ALTER TABLE dbo.CustomerPaymentSettings DROP CONSTRAINT DF_CPS_PricesIncludeTax;
IF COL_LENGTH(N'dbo.CustomerPaymentSettings', N'PricesIncludeTaxDefault') IS NOT NULL ALTER TABLE dbo.CustomerPaymentSettings DROP COLUMN PricesIncludeTaxDefault;
IF COL_LENGTH(N'dbo.CustomerOrders', N'PricesIncludeTax') IS NOT NULL ALTER TABLE dbo.CustomerOrders DROP COLUMN PricesIncludeTax;
COMMIT;
PRINT N'134-rollback-order-prices-include-tax.sql: OK';
