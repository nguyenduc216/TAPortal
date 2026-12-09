-- INVOICE-DRAFT-CONFIRM - the buyer checks a draft e-invoice before it is signed (operator 2026-12-09). Change INVOICE-DRAFT-CONFIRM-CHG-20261209T160453Z-EE4A36.
--   dbo.CustomerOrders.InvoiceBuyerCheck    WAITING (a draft made on purpose waits for the buyer), CONFIRMED, DISPUTED; NULL: no check.
--   dbo.CustomerOrders.InvoiceBuyerCheckAt  when that state was set (UTC).
--   dbo.CustomerOrders.InvoiceBuyerNote     what the buyer says is wrong (DISPUTED).
--   dbo.ZaloOaInvoiceDraftSends             one row per order whose draft was announced to the buyer (Zalo chat or ZNS), with the reminder time.
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 106.
-- Adds three nullable columns and one new table; no existing row changes. Idempotent.
-- Verify: database/scripts/199-verify-invoice-draft-confirm.sql. Rollback: database/scripts/200-rollback-invoice-draft-confirm.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
-- Equivalent required positive guard: DB_NAME() = 'TAPortalSys'. No USE statement.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.CustomerOrders', N'U') IS NULL
 THROW 51001, 'Precondition failed: dbo.CustomerOrders missing; no changes executed', 1;
IF COL_LENGTH(N'dbo.CustomerOrders', N'InvoiceBuyerCheck') IS NULL
BEGIN
    ALTER TABLE dbo.CustomerOrders ADD InvoiceBuyerCheck varchar(10) NULL;
    PRINT N'dbo.CustomerOrders.InvoiceBuyerCheck added';
END ELSE PRINT N'dbo.CustomerOrders.InvoiceBuyerCheck exists';
IF COL_LENGTH(N'dbo.CustomerOrders', N'InvoiceBuyerCheckAt') IS NULL
BEGIN
    ALTER TABLE dbo.CustomerOrders ADD InvoiceBuyerCheckAt datetime2(3) NULL;
    PRINT N'dbo.CustomerOrders.InvoiceBuyerCheckAt added';
END ELSE PRINT N'dbo.CustomerOrders.InvoiceBuyerCheckAt exists';
IF COL_LENGTH(N'dbo.CustomerOrders', N'InvoiceBuyerNote') IS NULL
BEGIN
    ALTER TABLE dbo.CustomerOrders ADD InvoiceBuyerNote nvarchar(500) NULL;
    PRINT N'dbo.CustomerOrders.InvoiceBuyerNote added';
END ELSE PRINT N'dbo.CustomerOrders.InvoiceBuyerNote exists';
IF OBJECT_ID(N'dbo.ZaloOaInvoiceDraftSends', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ZaloOaInvoiceDraftSends (
        OrderId uniqueidentifier NOT NULL CONSTRAINT PK_ZaloOaInvoiceDraftSends PRIMARY KEY,
        UserId varchar(40) NOT NULL,
        SentAt datetime2(3) NOT NULL CONSTRAINT DF_ZaloOaInvoiceDraftSends_SentAt DEFAULT SYSUTCDATETIME(),
        RemindedAt datetime2(3) NULL,
        Result nvarchar(500) NULL
    );
    PRINT N'dbo.ZaloOaInvoiceDraftSends created';
END ELSE PRINT N'dbo.ZaloOaInvoiceDraftSends exists';
COMMIT;
PRINT N'107-invoice-draft-confirm.sql: OK';
