-- CUSTOMER-PORTAL-FOUNDATION - ROLLBACK of migrations/090-product-sale-page.sql.
-- Drops the product sale token (its QR links stop working), the product description and the unlimited flag.
-- Deploy the previous TACustomerPortal.Web and TAPortal.Web first: the current ones use these columns.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.CustomerProducts') AND name = N'UX_CustomerProducts_SaleToken')
    DROP INDEX UX_CustomerProducts_SaleToken ON dbo.CustomerProducts;
IF COL_LENGTH(N'dbo.CustomerProducts', N'SaleToken') IS NOT NULL ALTER TABLE dbo.CustomerProducts DROP COLUMN SaleToken;
IF COL_LENGTH(N'dbo.CustomerProducts', N'Description') IS NOT NULL ALTER TABLE dbo.CustomerProducts DROP COLUMN Description;
IF OBJECT_ID(N'DF_Customers_UnlimitedTransactions', N'D') IS NOT NULL ALTER TABLE dbo.Customers DROP CONSTRAINT DF_Customers_UnlimitedTransactions;
IF COL_LENGTH(N'dbo.Customers', N'UnlimitedTransactions') IS NOT NULL ALTER TABLE dbo.Customers DROP COLUMN UnlimitedTransactions;
COMMIT;
PRINT N'168-rollback-product-sale-page.sql: OK';
