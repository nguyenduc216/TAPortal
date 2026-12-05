-- CUSTOMER-PORTAL-FOUNDATION - ROLLBACK of migrations/103-product-storefront.sql.
-- Drops the storefront, the extra product pictures and the promotion / storefront columns of dbo.CustomerProducts.
-- Deploy the previous applications first: the current ones use them.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.CustomerStorefronts', N'U') IS NOT NULL DROP TABLE dbo.CustomerStorefronts;
IF OBJECT_ID(N'dbo.CustomerProductImages', N'U') IS NOT NULL DROP TABLE dbo.CustomerProductImages;
IF COL_LENGTH(N'dbo.CustomerProducts', N'PromoLabel') IS NOT NULL ALTER TABLE dbo.CustomerProducts DROP COLUMN PromoLabel;
IF COL_LENGTH(N'dbo.CustomerProducts', N'PromoPrice') IS NOT NULL ALTER TABLE dbo.CustomerProducts DROP COLUMN PromoPrice;
IF OBJECT_ID(N'DF_CustomerProducts_ShowInStore', N'D') IS NOT NULL ALTER TABLE dbo.CustomerProducts DROP CONSTRAINT DF_CustomerProducts_ShowInStore;
IF COL_LENGTH(N'dbo.CustomerProducts', N'ShowInStore') IS NOT NULL ALTER TABLE dbo.CustomerProducts DROP COLUMN ShowInStore;
COMMIT;
PRINT N'192-rollback-product-storefront.sql: OK';
