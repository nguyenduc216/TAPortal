-- CUSTOMER-PORTAL-FOUNDATION - product sale page switch (operator 2026-12-03). Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261202T235154Z-ED1D98.
--   dbo.CustomerProducts.SalePageOn  the seller ticks "QR và trang bán hàng" on the product: only then the product has its
--                                    sale page (/sp/{token}) and QR. For T.A (the company sharing the system Zalo OA) the
--                                    products with it on are also the choices of the OA's step 2. Replaces ShowOnZaloOa
--                                    (migration 092), which the applications no longer read.
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 092 (093 reserved).
-- Adds one defaulted column; no existing row changes. Idempotent.
-- Verify: database/scripts/175-verify-product-sale-page-switch.sql. Rollback: database/scripts/176-rollback-product-sale-page-switch.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
-- Equivalent required positive guard: DB_NAME() = 'TAPortalSys'. No USE statement.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.CustomerProducts', N'U') IS NULL
 THROW 51001, 'Precondition failed: dbo.CustomerProducts missing; no changes executed', 1;
IF COL_LENGTH(N'dbo.CustomerProducts', N'SalePageOn') IS NULL
BEGIN
    ALTER TABLE dbo.CustomerProducts ADD SalePageOn bit NOT NULL CONSTRAINT DF_CustomerProducts_SalePageOn DEFAULT 0;
    PRINT N'dbo.CustomerProducts.SalePageOn added';
END ELSE PRINT N'dbo.CustomerProducts.SalePageOn exists';
COMMIT;
PRINT N'094-product-sale-page-switch.sql: OK';
