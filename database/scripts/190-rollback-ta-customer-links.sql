-- CUSTOMER-PORTAL-FOUNDATION - ROLLBACK of migrations/102-ta-customer-links.sql.
-- Drops the T.A customer link. Deploy the previous applications first: the current ones use it.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.CustomerBuyers') AND name = N'UX_CB_Customer_Linked') DROP INDEX UX_CB_Customer_Linked ON dbo.CustomerBuyers;
IF OBJECT_ID(N'FK_CB_LinkedCustomer', N'F') IS NOT NULL ALTER TABLE dbo.CustomerBuyers DROP CONSTRAINT FK_CB_LinkedCustomer;
IF COL_LENGTH(N'dbo.CustomerBuyers', N'LinkedCustomerId') IS NOT NULL ALTER TABLE dbo.CustomerBuyers DROP COLUMN LinkedCustomerId;
COMMIT;
PRINT N'190-rollback-ta-customer-links.sql: OK';
