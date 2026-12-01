-- CUSTOMER-PORTAL-FOUNDATION - "Sản phẩm: đơn giá đã gồm VAT hay chưa" (operator 2026-12-01): each product says whether its
-- price includes VAT; a new product starts from Cài đặt thanh toán (PricesIncludeTaxDefault).
--   dbo.CustomerProducts.PriceIncludesTax bit NOT NULL DEFAULT 1: products saved before had prices including VAT, so they keep 1.
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 080.
-- Adds one column with a default; no existing value changes meaning. Idempotent.
-- Verify: database/scripts/149-verify-product-price-includes-tax.sql. Rollback: database/scripts/150-rollback-product-price-includes-tax.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.CustomerProducts', N'U') IS NULL
 THROW 51001, 'Precondition failed: dbo.CustomerProducts missing; no changes executed', 1;
IF COL_LENGTH(N'dbo.CustomerProducts', N'PriceIncludesTax') IS NULL
BEGIN
    ALTER TABLE dbo.CustomerProducts ADD PriceIncludesTax bit NOT NULL CONSTRAINT DF_CustomerProducts_PriceIncludesTax DEFAULT (1);
    PRINT N'dbo.CustomerProducts.PriceIncludesTax added';
END ELSE PRINT N'dbo.CustomerProducts.PriceIncludesTax exists';
COMMIT;
PRINT N'081-product-price-includes-tax.sql: OK';
