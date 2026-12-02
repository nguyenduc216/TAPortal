-- CUSTOMER-PORTAL-FOUNDATION - e-invoice by Zalo (operator 2026-12-02): once an order's e-invoice is issued, the buyer's linked
-- Zalo chat of the system OA gets the invoice number, lookup code and a "Xem hóa đơn" link (the order's payment page). Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261202T141207Z-C3F05D.
--   dbo.ZaloOaInvoiceSends  one row per order whose issued invoice was sent in the chat (never twice).
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 086.
-- Creates one new table; no existing object or row changes. Idempotent.
-- Verify: database/scripts/161-verify-zalo-oa-invoice-sends.sql. Rollback: database/scripts/162-rollback-zalo-oa-invoice-sends.sql.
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
IF OBJECT_ID(N'dbo.ZaloOaInvoiceSends', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ZaloOaInvoiceSends (
        OrderId uniqueidentifier NOT NULL CONSTRAINT PK_ZaloOaInvoiceSends PRIMARY KEY,
        UserId varchar(40) NOT NULL,
        SentAt datetime2(3) NOT NULL CONSTRAINT DF_ZaloOaInvoiceSends_SentAt DEFAULT SYSUTCDATETIME(),
        Result nvarchar(500) NULL
    );
    PRINT N'dbo.ZaloOaInvoiceSends created';
END ELSE PRINT N'dbo.ZaloOaInvoiceSends exists';
COMMIT;
PRINT N'087-zalo-oa-invoice-sends.sql: OK';
