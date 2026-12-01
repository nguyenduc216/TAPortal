-- CUSTOMER-PORTAL-FOUNDATION - ROLLBACK of migrations/081-product-price-includes-tax.sql.
-- Drops dbo.CustomerProducts.PriceIncludesTax: products saved "chưa VAT" would then read as prices including VAT.
-- Deploy the previous TACustomerPortal.Web first: the current one reads this column.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.DF_CustomerProducts_PriceIncludesTax', N'D') IS NOT NULL ALTER TABLE dbo.CustomerProducts DROP CONSTRAINT DF_CustomerProducts_PriceIncludesTax;
IF COL_LENGTH(N'dbo.CustomerProducts', N'PriceIncludesTax') IS NOT NULL ALTER TABLE dbo.CustomerProducts DROP COLUMN PriceIncludesTax;
COMMIT;
PRINT N'150-rollback-product-price-includes-tax.sql: OK';
