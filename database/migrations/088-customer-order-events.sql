-- CUSTOMER-PORTAL-FOUNDATION - order history (operator 2026-12-02): who made the QR, cancelled the order or asked for the
-- invoice, and every Zalo message sent to the buyer about the order with its exact text. Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261202T150657Z-6BF733.
--   dbo.CustomerOrderEvents  one row per thing done on an order (append only).
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 087.
-- Creates one new table; no existing object or row changes. Idempotent.
-- Verify: database/scripts/163-verify-customer-order-events.sql. Rollback: database/scripts/164-rollback-customer-order-events.sql.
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
IF OBJECT_ID(N'dbo.CustomerOrderEvents', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.CustomerOrderEvents (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_CustomerOrderEvents PRIMARY KEY,
        CustomerId uniqueidentifier NOT NULL,
        OrderId uniqueidentifier NOT NULL,
        At datetime2(3) NOT NULL CONSTRAINT DF_CustomerOrderEvents_At DEFAULT SYSUTCDATETIME(),
        Kind varchar(30) NOT NULL,
        ActorUserId uniqueidentifier NULL,
        Actor nvarchar(150) NULL,
        Channel varchar(20) NULL,
        Recipient nvarchar(200) NULL,
        Content nvarchar(4000) NULL,
        Ok bit NOT NULL CONSTRAINT DF_CustomerOrderEvents_Ok DEFAULT 1,
        Error nvarchar(500) NULL
    );
    CREATE INDEX IX_CustomerOrderEvents_Order ON dbo.CustomerOrderEvents(CustomerId, OrderId, At);
    PRINT N'dbo.CustomerOrderEvents created';
END ELSE PRINT N'dbo.CustomerOrderEvents exists';
COMMIT;
PRINT N'088-customer-order-events.sql: OK';
