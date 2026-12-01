-- CUSTOMER-PORTAL-FOUNDATION - "Hóa đơn của đơn: xuất hóa đơn / xuất hóa đơn nháp / không xuất" (operator 2026-12-01): each
-- order says how its e-invoice is made when it is paid in full (by QR or by "Hoàn thành đơn").
--   dbo.CustomerOrders.InvoiceIssueMode varchar(10) NULL, CHECK IN ('SIGNED','DRAFT'): NULL follows the e-invoice settings,
--   as every existing order did; AutoIssueInvoice=0 still means no invoice.
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 081.
-- Adds one nullable column; no existing value changes. Idempotent.
-- Verify: database/scripts/151-verify-order-invoice-issue-mode.sql. Rollback: database/scripts/152-rollback-order-invoice-issue-mode.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.CustomerOrders', N'U') IS NULL
 THROW 51001, 'Precondition failed: dbo.CustomerOrders missing; no changes executed', 1;
IF COL_LENGTH(N'dbo.CustomerOrders', N'InvoiceIssueMode') IS NULL
BEGIN
    ALTER TABLE dbo.CustomerOrders ADD InvoiceIssueMode varchar(10) NULL
        CONSTRAINT CK_CustomerOrders_InvoiceIssueMode CHECK (InvoiceIssueMode IN ('SIGNED','DRAFT'));
    PRINT N'dbo.CustomerOrders.InvoiceIssueMode added';
END ELSE PRINT N'dbo.CustomerOrders.InvoiceIssueMode exists';
COMMIT;
PRINT N'082-order-invoice-issue-mode.sql: OK';
