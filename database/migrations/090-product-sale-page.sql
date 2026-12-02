-- CUSTOMER-PORTAL-FOUNDATION - product sale page and unlimited accounts (operator 2026-12-03). Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261202T201400Z-006C51.
--   dbo.CustomerProducts.Description  the product's details shown on its sale page.
--   dbo.CustomerProducts.SaleToken    random token of the product's public sale page (/sp/{token}) and its QR; unique when set.
--   dbo.Customers.UnlimitedTransactions  set by T.A Admin for a customer whose reconciliation transactions are not counted.
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 089.
-- Adds nullable/defaulted columns and one filtered index; no existing row changes. Idempotent.
-- Verify: database/scripts/167-verify-product-sale-page.sql. Rollback: database/scripts/168-rollback-product-sale-page.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
-- Equivalent required positive guard: DB_NAME() = 'TAPortalSys'. No USE statement.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.CustomerProducts', N'U') IS NULL OR OBJECT_ID(N'dbo.Customers', N'U') IS NULL
 THROW 51001, 'Precondition failed: dbo.CustomerProducts or dbo.Customers missing; no changes executed', 1;
IF COL_LENGTH(N'dbo.CustomerProducts', N'Description') IS NULL
    ALTER TABLE dbo.CustomerProducts ADD Description nvarchar(2000) NULL;
IF COL_LENGTH(N'dbo.CustomerProducts', N'SaleToken') IS NULL
    ALTER TABLE dbo.CustomerProducts ADD SaleToken varchar(40) NULL;
IF COL_LENGTH(N'dbo.Customers', N'UnlimitedTransactions') IS NULL
    ALTER TABLE dbo.Customers ADD UnlimitedTransactions bit NOT NULL CONSTRAINT DF_Customers_UnlimitedTransactions DEFAULT 0;
COMMIT;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.CustomerProducts') AND name = N'UX_CustomerProducts_SaleToken')
    EXEC(N'CREATE UNIQUE INDEX UX_CustomerProducts_SaleToken ON dbo.CustomerProducts(SaleToken) WHERE SaleToken IS NOT NULL;');
PRINT N'090-product-sale-page.sql: OK';
