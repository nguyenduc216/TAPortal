-- CUSTOMER-PORTAL-FOUNDATION - Order prices before or including VAT (operator 2026-11-29: "mặc định là chưa bao gồm VAT ...
-- cài đặt mặc định cho từng tài khoản ... trên đơn hàng vẫn có thể điều chỉnh").
--   dbo.CustomerPaymentSettings.PricesIncludeTaxDefault: the company default for new orders, 0 = prices before VAT.
--   dbo.CustomerOrders.PricesIncludeTax: how the order's prices were typed, so a draft order can be edited the same way.
--   NULL = an order created before this change (its prices were typed including VAT).
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 071 (072 is a
-- one-off data script, not in git). Adds two columns; no existing row is changed. Idempotent.
-- Verify: database/scripts/133-verify-order-prices-include-tax.sql. Rollback: database/scripts/134-rollback-order-prices-include-tax.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.CustomerPaymentSettings', N'U') IS NULL OR OBJECT_ID(N'dbo.CustomerOrders', N'U') IS NULL
 THROW 51001, 'Precondition failed: dbo.CustomerPaymentSettings / dbo.CustomerOrders missing (run 011 first); no changes executed', 1;
IF COL_LENGTH(N'dbo.CustomerPaymentSettings', N'PricesIncludeTaxDefault') IS NULL
BEGIN
    ALTER TABLE dbo.CustomerPaymentSettings ADD PricesIncludeTaxDefault bit NOT NULL CONSTRAINT DF_CPS_PricesIncludeTax DEFAULT 0;
    PRINT N'dbo.CustomerPaymentSettings.PricesIncludeTaxDefault added';
END ELSE PRINT N'dbo.CustomerPaymentSettings.PricesIncludeTaxDefault exists';
IF COL_LENGTH(N'dbo.CustomerOrders', N'PricesIncludeTax') IS NULL
BEGIN
    ALTER TABLE dbo.CustomerOrders ADD PricesIncludeTax bit NULL;
    PRINT N'dbo.CustomerOrders.PricesIncludeTax added';
END ELSE PRINT N'dbo.CustomerOrders.PricesIncludeTax exists';
COMMIT;
PRINT N'073-order-prices-include-tax.sql: OK';
