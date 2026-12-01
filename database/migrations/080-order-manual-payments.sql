-- CUSTOMER-PORTAL-FOUNDATION - "Hoàn thành đơn hàng" (operator 2026-12-01): the buyer paid outside the order's QR (cash, or a
-- transfer the bank did not report on the QR), so staff record the amount and how it was paid, and the order's payment status
-- follows the amount: paid in full -> PAID (e-invoice only when ticked), less -> PARTIALLY_PAID.
--   dbo.CustomerOrderManualPayments: one row per amount recorded by hand on an order (who, when, how, note). The order's
--   PaidAmount still counts every payment; these rows say which part was recorded by hand.
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 079.
-- New table only; no existing row is changed. Idempotent.
-- Verify: database/scripts/147-verify-order-manual-payments.sql. Rollback: database/scripts/148-rollback-order-manual-payments.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.Customers', N'U') IS NULL OR OBJECT_ID(N'dbo.CustomerOrders', N'U') IS NULL
 THROW 51001, 'Precondition failed: dbo.Customers / dbo.CustomerOrders missing; no changes executed', 1;
IF OBJECT_ID(N'dbo.CustomerOrderManualPayments', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.CustomerOrderManualPayments
    (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_CustomerOrderManualPayments PRIMARY KEY,
        CustomerId uniqueidentifier NOT NULL CONSTRAINT FK_COMP_Customer REFERENCES dbo.Customers(Id),
        OrderId uniqueidentifier NOT NULL CONSTRAINT FK_COMP_Order REFERENCES dbo.CustomerOrders(Id),
        Amount decimal(18,0) NOT NULL,
        Method varchar(10) NOT NULL,
        Note nvarchar(500) NULL,
        PaidAt datetime2(3) NOT NULL CONSTRAINT DF_COMP_PaidAt DEFAULT SYSUTCDATETIME(),
        CreatedAt datetime2(3) NOT NULL CONSTRAINT DF_COMP_CreatedAt DEFAULT SYSUTCDATETIME(),
        CreatedBy uniqueidentifier NULL,
        CONSTRAINT CK_COMP_Amount CHECK (Amount > 0),
        CONSTRAINT CK_COMP_Method CHECK (Method IN ('CASH','TRANSFER'))
    );
    CREATE INDEX IX_COMP_Order ON dbo.CustomerOrderManualPayments(OrderId) INCLUDE (Amount);
    PRINT N'dbo.CustomerOrderManualPayments created';
END ELSE PRINT N'dbo.CustomerOrderManualPayments exists';
COMMIT;
PRINT N'080-order-manual-payments.sql: OK';
