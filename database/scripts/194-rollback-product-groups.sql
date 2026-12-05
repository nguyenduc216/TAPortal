-- CUSTOMER-PORTAL-FOUNDATION - ROLLBACK of migrations/104-product-groups.sql.
-- Drops dbo.CustomerProducts.GroupName and StoreSort. Deploy the previous applications first: the current ones use them.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'DF_CustomerProducts_StoreSort', N'D') IS NOT NULL ALTER TABLE dbo.CustomerProducts DROP CONSTRAINT DF_CustomerProducts_StoreSort;
IF COL_LENGTH(N'dbo.CustomerProducts', N'StoreSort') IS NOT NULL ALTER TABLE dbo.CustomerProducts DROP COLUMN StoreSort;
IF COL_LENGTH(N'dbo.CustomerProducts', N'GroupName') IS NOT NULL ALTER TABLE dbo.CustomerProducts DROP COLUMN GroupName;
COMMIT;
PRINT N'194-rollback-product-groups.sql: OK';
