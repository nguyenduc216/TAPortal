-- SERVICE-PACKAGES - ROLLBACK of migrations/096-service-sync-and-overage-bills.sql.
-- Gives every HELD payment webhook back to the processor (RECEIVED), restores CK_TWI_Status without HELD, drops the added
-- inbox columns, dbo.ServiceUsageEntries.BillId and dbo.ServiceOverageBills (bills recorded since are lost).
-- The applications read these columns: deploy the previous build before running this outside the dry-run.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF COL_LENGTH(N'dbo.TingeeWebhookInbox', N'HeldCustomerId') IS NOT NULL
 EXEC sp_executesql N'UPDATE dbo.TingeeWebhookInbox SET Status=''RECEIVED'' WHERE Status=''HELD''';
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(N'dbo.TingeeWebhookInbox') AND name = N'CK_TWI_Status' AND definition LIKE N'%HELD%')
BEGIN
 ALTER TABLE dbo.TingeeWebhookInbox DROP CONSTRAINT CK_TWI_Status;
 ALTER TABLE dbo.TingeeWebhookInbox WITH CHECK ADD CONSTRAINT CK_TWI_Status
  CHECK (Status IN ('RECEIVED','PROCESSING','PROCESSED','FAILED','IGNORED','UNMATCHED'));
END
IF COL_LENGTH(N'dbo.TingeeWebhookInbox', N'HeldCustomerId') IS NOT NULL ALTER TABLE dbo.TingeeWebhookInbox DROP COLUMN HeldCustomerId;
IF COL_LENGTH(N'dbo.TingeeWebhookInbox', N'HeldAt') IS NOT NULL ALTER TABLE dbo.TingeeWebhookInbox DROP COLUMN HeldAt;
IF OBJECT_ID(N'dbo.DF_TWI_NoAutoInvoice', N'D') IS NOT NULL ALTER TABLE dbo.TingeeWebhookInbox DROP CONSTRAINT DF_TWI_NoAutoInvoice;
IF COL_LENGTH(N'dbo.TingeeWebhookInbox', N'NoAutoInvoice') IS NOT NULL ALTER TABLE dbo.TingeeWebhookInbox DROP COLUMN NoAutoInvoice;
IF OBJECT_ID(N'dbo.FK_SUE_Bill', N'F') IS NOT NULL ALTER TABLE dbo.ServiceUsageEntries DROP CONSTRAINT FK_SUE_Bill;
IF COL_LENGTH(N'dbo.ServiceUsageEntries', N'BillId') IS NOT NULL ALTER TABLE dbo.ServiceUsageEntries DROP COLUMN BillId;
IF OBJECT_ID(N'dbo.ServiceOverageBills', N'U') IS NOT NULL DROP TABLE dbo.ServiceOverageBills;
COMMIT;
PRINT N'178-rollback-service-sync-and-overage-bills.sql: OK';
