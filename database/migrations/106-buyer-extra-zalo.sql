-- ZALO-MINI-APP - more Zalo numbers per buyer, per kind of message (operator 2026-12-09). Change ZALO-MINI-APP-CHG-20261209T115024Z-426DD2.
--   dbo.CustomerBuyers.ZaloPaymentPhones  more numbers (comma separated) that also get the payment request (ZNS "Yêu cầu chuyển khoản").
--   dbo.CustomerBuyers.ZaloInvoicePhones  more numbers (comma separated) that also get the e-invoice link (ZNS hóa đơn điện tử).
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 105.
-- Adds two nullable columns; no existing row changes. Idempotent.
-- Verify: database/scripts/197-verify-buyer-extra-zalo.sql. Rollback: database/scripts/198-rollback-buyer-extra-zalo.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
-- Equivalent required positive guard: DB_NAME() = 'TAPortalSys'. No USE statement.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.CustomerBuyers', N'U') IS NULL
 THROW 51001, 'Precondition failed: dbo.CustomerBuyers missing; no changes executed', 1;
IF COL_LENGTH(N'dbo.CustomerBuyers', N'ZaloPaymentPhones') IS NULL
BEGIN
    ALTER TABLE dbo.CustomerBuyers ADD ZaloPaymentPhones nvarchar(200) NULL;
    PRINT N'dbo.CustomerBuyers.ZaloPaymentPhones added';
END ELSE PRINT N'dbo.CustomerBuyers.ZaloPaymentPhones exists';
IF COL_LENGTH(N'dbo.CustomerBuyers', N'ZaloInvoicePhones') IS NULL
BEGIN
    ALTER TABLE dbo.CustomerBuyers ADD ZaloInvoicePhones nvarchar(200) NULL;
    PRINT N'dbo.CustomerBuyers.ZaloInvoicePhones added';
END ELSE PRINT N'dbo.CustomerBuyers.ZaloInvoicePhones exists';
COMMIT;
PRINT N'106-buyer-extra-zalo.sql: OK';
