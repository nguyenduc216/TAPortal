-- CUSTOMER-PORTAL-FOUNDATION - ROLLBACK of migrations/088-customer-order-events.sql.
-- Drops dbo.CustomerOrderEvents (order history: QR, cancel, invoice requests, Zalo messages). The applications skip the
-- history when the table is missing, so they may stay deployed.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.CustomerOrderEvents', N'U') IS NOT NULL DROP TABLE dbo.CustomerOrderEvents;
COMMIT;
PRINT N'164-rollback-customer-order-events.sql: OK';
