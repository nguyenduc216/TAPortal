-- CUSTOMER-PORTAL-FOUNDATION - ROLLBACK of migrations/097-package-sale-activations.sql.
-- Drops the activation log and the product's package link. Deploy the previous applications first: the current ones use them.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.PackageSaleActivations', N'U') IS NOT NULL DROP TABLE dbo.PackageSaleActivations;
IF OBJECT_ID(N'FK_CustomerProducts_ServicePackage', N'F') IS NOT NULL ALTER TABLE dbo.CustomerProducts DROP CONSTRAINT FK_CustomerProducts_ServicePackage;
IF COL_LENGTH(N'dbo.CustomerProducts', N'ServicePackageId') IS NOT NULL ALTER TABLE dbo.CustomerProducts DROP COLUMN ServicePackageId;
COMMIT;
PRINT N'180-rollback-package-sale-activations.sql: OK';
