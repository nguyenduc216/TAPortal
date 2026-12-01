-- CUSTOMER-PORTAL-FOUNDATION - ROLLBACK of migrations/082-order-invoice-issue-mode.sql.
-- Drops dbo.CustomerOrders.InvoiceIssueMode: orders set to "xuất hóa đơn nháp" then follow the e-invoice settings again.
-- Deploy the previous TACustomerPortal.Web first: the current one reads this column.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.CK_CustomerOrders_InvoiceIssueMode', N'C') IS NOT NULL ALTER TABLE dbo.CustomerOrders DROP CONSTRAINT CK_CustomerOrders_InvoiceIssueMode;
IF COL_LENGTH(N'dbo.CustomerOrders', N'InvoiceIssueMode') IS NOT NULL ALTER TABLE dbo.CustomerOrders DROP COLUMN InvoiceIssueMode;
COMMIT;
PRINT N'152-rollback-order-invoice-issue-mode.sql: OK';
