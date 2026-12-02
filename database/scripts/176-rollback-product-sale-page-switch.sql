-- CUSTOMER-PORTAL-FOUNDATION - ROLLBACK of migrations/094-product-sale-page-switch.sql.
-- Drops the sale page switch. Deploy the previous applications first: the current ones use it.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'DF_CustomerProducts_SalePageOn', N'D') IS NOT NULL ALTER TABLE dbo.CustomerProducts DROP CONSTRAINT DF_CustomerProducts_SalePageOn;
IF COL_LENGTH(N'dbo.CustomerProducts', N'SalePageOn') IS NOT NULL ALTER TABLE dbo.CustomerProducts DROP COLUMN SalePageOn;
COMMIT;
PRINT N'176-rollback-product-sale-page-switch.sql: OK';
