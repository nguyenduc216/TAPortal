-- CUSTOMER-PORTAL-FOUNDATION - product groups on the storefront (operator 2026-12-05). Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261203T005354Z-CDED0B.
--   dbo.CustomerProducts.GroupName   the product's group ("Kế toán – thuế", "Gói Hóa đơn tự động"); the storefront shows one section per group.
--   dbo.CustomerProducts.StoreSort   order on the storefront (smaller first); groups follow their first product.
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 103.
-- Adds two columns (one with a default); no existing row changes. Idempotent.
-- Verify: database/scripts/193-verify-product-groups.sql. Rollback: database/scripts/194-rollback-product-groups.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
-- Equivalent required positive guard: DB_NAME() = 'TAPortalSys'. No USE statement.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.CustomerProducts', N'U') IS NULL OR COL_LENGTH(N'dbo.CustomerProducts', N'ShowInStore') IS NULL
 THROW 51001, 'Precondition failed: dbo.CustomerProducts.ShowInStore (migration 103) missing; no changes executed', 1;

IF COL_LENGTH(N'dbo.CustomerProducts', N'GroupName') IS NULL
BEGIN
    ALTER TABLE dbo.CustomerProducts ADD GroupName nvarchar(100) NULL;
    PRINT N'dbo.CustomerProducts.GroupName added';
END ELSE PRINT N'dbo.CustomerProducts.GroupName exists';
IF COL_LENGTH(N'dbo.CustomerProducts', N'StoreSort') IS NULL
BEGIN
    ALTER TABLE dbo.CustomerProducts ADD StoreSort int NOT NULL CONSTRAINT DF_CustomerProducts_StoreSort DEFAULT (0);
    PRINT N'dbo.CustomerProducts.StoreSort added';
END ELSE PRINT N'dbo.CustomerProducts.StoreSort exists';
COMMIT;
PRINT N'104-product-groups.sql: OK';
