-- SERVICE-PACKAGES phases 3-4 (operator 2026-12-03).
-- Phase 3: a payment webhook of a company whose sync is stopped (no transaction left on Cơ bản / no plan, or overage debt
-- overdue) stays in the inbox as HELD with the company (HeldCustomerId); when it is released after buying, NoAutoInvoice=1
-- applies it without issuing the invoice automatically (choice "đồng bộ, xuất hóa đơn tay").
-- Phase 4: dbo.ServiceOverageBills, one bill (phiếu thu) per company and month for the overage entries of the usage ledger
-- (dbo.ServiceUsageEntries.BillId). Change SERVICE-PACKAGES-CHG-20261203T000013Z-19B013 (phases 3-4 follow-up).
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 094-product-sale-page-switch.
-- Executed 2026-12-03T00:27:00Z under the name 094-service-sync-and-overage-bills.sql; renumbered 096 because another change used 094 the same day.
-- Widens CK_TWI_Status (adds HELD), adds nullable/defaulted columns and a new table; no existing row changes. Idempotent.
-- Verify: database/scripts/177-verify-service-sync-and-overage-bills.sql. Rollback: database/scripts/178-rollback-service-sync-and-overage-bills.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
-- Equivalent required positive guard: DB_NAME() = 'TAPortalSys'. No USE statement.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.TingeeWebhookInbox', N'U') IS NULL OR OBJECT_ID(N'dbo.ServiceUsageEntries', N'U') IS NULL
   OR COL_LENGTH(N'dbo.Customers', N'UnlimitedTransactions') IS NULL
 THROW 51001, 'Precondition failed: migrations 011/090/093 missing; no changes executed', 1;

IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(N'dbo.TingeeWebhookInbox') AND name = N'CK_TWI_Status' AND definition LIKE N'%HELD%')
BEGIN
 IF OBJECT_ID(N'dbo.CK_TWI_Status', N'C') IS NOT NULL ALTER TABLE dbo.TingeeWebhookInbox DROP CONSTRAINT CK_TWI_Status;
 ALTER TABLE dbo.TingeeWebhookInbox WITH CHECK ADD CONSTRAINT CK_TWI_Status
  CHECK (Status IN ('RECEIVED','PROCESSING','PROCESSED','FAILED','IGNORED','UNMATCHED','HELD'));
 PRINT N'CK_TWI_Status widened (HELD)';
END ELSE PRINT N'CK_TWI_Status already has HELD';
IF COL_LENGTH(N'dbo.TingeeWebhookInbox', N'HeldCustomerId') IS NULL BEGIN ALTER TABLE dbo.TingeeWebhookInbox ADD HeldCustomerId uniqueidentifier NULL; PRINT N'dbo.TingeeWebhookInbox.HeldCustomerId added'; END ELSE PRINT N'dbo.TingeeWebhookInbox.HeldCustomerId exists';
IF COL_LENGTH(N'dbo.TingeeWebhookInbox', N'HeldAt') IS NULL BEGIN ALTER TABLE dbo.TingeeWebhookInbox ADD HeldAt datetime2(3) NULL; PRINT N'dbo.TingeeWebhookInbox.HeldAt added'; END ELSE PRINT N'dbo.TingeeWebhookInbox.HeldAt exists';
IF COL_LENGTH(N'dbo.TingeeWebhookInbox', N'NoAutoInvoice') IS NULL BEGIN ALTER TABLE dbo.TingeeWebhookInbox ADD NoAutoInvoice bit NOT NULL CONSTRAINT DF_TWI_NoAutoInvoice DEFAULT 0; PRINT N'dbo.TingeeWebhookInbox.NoAutoInvoice added'; END ELSE PRINT N'dbo.TingeeWebhookInbox.NoAutoInvoice exists';

IF OBJECT_ID(N'dbo.ServiceOverageBills', N'U') IS NULL
BEGIN
 CREATE TABLE dbo.ServiceOverageBills (
  Id uniqueidentifier NOT NULL CONSTRAINT PK_ServiceOverageBills PRIMARY KEY CONSTRAINT DF_SOB_Id DEFAULT NEWSEQUENTIALID(),
  BillNo varchar(30) NOT NULL CONSTRAINT UQ_SOB_BillNo UNIQUE,
  CustomerId uniqueidentifier NOT NULL CONSTRAINT FK_SOB_Customer REFERENCES dbo.Customers(Id),
  PeriodYear int NOT NULL,
  PeriodMonth int NOT NULL,
  Quantity int NOT NULL,
  Amount decimal(18,0) NOT NULL,
  Status varchar(20) NOT NULL CONSTRAINT DF_SOB_Status DEFAULT 'ISSUED',
  IssuedAt datetime2(3) NOT NULL CONSTRAINT DF_SOB_IssuedAt DEFAULT SYSUTCDATETIME(),
  DueAt datetime2(3) NOT NULL,
  PaidAt datetime2(3) NULL,
  PaidAmount decimal(18,0) NULL,
  PaymentMethod varchar(20) NULL,
  PaymentReference nvarchar(100) NULL,
  InvoiceNo nvarchar(50) NULL,
  ConfirmedBy uniqueidentifier NULL,
  CancelledAt datetime2(3) NULL,
  CancelledBy uniqueidentifier NULL,
  CancelReason nvarchar(300) NULL,
  CONSTRAINT CK_SOB_Status CHECK (Status IN ('ISSUED','PAID','CANCELLED')),
  CONSTRAINT CK_SOB_Month CHECK (PeriodMonth BETWEEN 1 AND 12),
  CONSTRAINT UQ_SOB_Period UNIQUE (CustomerId, PeriodYear, PeriodMonth));
 CREATE INDEX IX_SOB_Status ON dbo.ServiceOverageBills(Status, DueAt) INCLUDE(CustomerId, Amount);
 PRINT N'dbo.ServiceOverageBills created';
END ELSE PRINT N'dbo.ServiceOverageBills exists';
IF COL_LENGTH(N'dbo.ServiceUsageEntries', N'BillId') IS NULL
BEGIN
 ALTER TABLE dbo.ServiceUsageEntries ADD BillId uniqueidentifier NULL CONSTRAINT FK_SUE_Bill REFERENCES dbo.ServiceOverageBills(Id);
 PRINT N'dbo.ServiceUsageEntries.BillId added';
END ELSE PRINT N'dbo.ServiceUsageEntries.BillId exists';
COMMIT;
PRINT N'096-service-sync-and-overage-bills.sql: OK';
