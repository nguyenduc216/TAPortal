-- SERVICE-PACKAGES phase 2 - usage ledger (operator 2026-12-03): every incoming transaction on a company's connected bank
-- accounts is counted once against its package (dbo.ServiceUsageEntries); alerts at 20%, 5% and 0% are sent once per
-- purchase and threshold (dbo.ServiceUsageAlerts). dbo.ServiceUsageState holds the last transaction that existed when this
-- migration ran: only later transactions are counted. Change SERVICE-PACKAGES-CHG-20261203T000013Z-19B013.
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 092.
-- Creates new tables only (plus the one state row the application needs); no existing row changes. Idempotent.
-- Verify: database/scripts/173-verify-service-usage-ledger.sql. Rollback: database/scripts/174-rollback-service-usage-ledger.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
-- Equivalent required positive guard: DB_NAME() = 'TAPortalSys'. No USE statement.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.PaymentTransactions', N'U') IS NULL OR OBJECT_ID(N'dbo.ServicePackagePurchases', N'U') IS NULL
   OR COL_LENGTH(N'dbo.ServicePackagePurchases', N'OverageUnitPrice') IS NULL
 THROW 51001, 'Precondition failed: migrations 019/018/089 missing; no changes executed', 1;

IF OBJECT_ID(N'dbo.ServiceUsageEntries', N'U') IS NULL
BEGIN
 CREATE TABLE dbo.ServiceUsageEntries (
  Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_ServiceUsageEntries PRIMARY KEY,
  CustomerId uniqueidentifier NOT NULL CONSTRAINT FK_SUE_Customer REFERENCES dbo.Customers(Id),
  PaymentTransactionId bigint NOT NULL CONSTRAINT FK_SUE_Transaction REFERENCES dbo.PaymentTransactions(Id),
  PurchaseId uniqueidentifier NULL CONSTRAINT FK_SUE_Purchase REFERENCES dbo.ServicePackagePurchases(Id),
  Kind varchar(20) NOT NULL,
  UnitPrice decimal(18,0) NOT NULL CONSTRAINT DF_SUE_UnitPrice DEFAULT 0,
  RemainingAfter int NULL,
  Amount decimal(18,0) NOT NULL,
  CreatedAt datetime2(3) NOT NULL CONSTRAINT DF_SUE_CreatedAt DEFAULT SYSUTCDATETIME(),
  CONSTRAINT CK_SUE_Kind CHECK (Kind IN ('QUOTA','OVERAGE','UNLIMITED','NO_QUOTA')),
  CONSTRAINT UQ_SUE_Transaction UNIQUE (PaymentTransactionId));
 CREATE INDEX IX_SUE_Customer ON dbo.ServiceUsageEntries(CustomerId, CreatedAt) INCLUDE(Kind, UnitPrice);
 PRINT N'dbo.ServiceUsageEntries created';
END ELSE PRINT N'dbo.ServiceUsageEntries exists';

IF OBJECT_ID(N'dbo.ServiceUsageAlerts', N'U') IS NULL
BEGIN
 CREATE TABLE dbo.ServiceUsageAlerts (
  Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_ServiceUsageAlerts PRIMARY KEY,
  CustomerId uniqueidentifier NOT NULL CONSTRAINT FK_SUA_Customer REFERENCES dbo.Customers(Id),
  Threshold int NOT NULL,
  BasisPurchaseId uniqueidentifier NOT NULL,
  CreatedAt datetime2(3) NOT NULL CONSTRAINT DF_SUA_CreatedAt DEFAULT SYSUTCDATETIME(),
  CONSTRAINT UQ_SUA UNIQUE (CustomerId, Threshold, BasisPurchaseId));
 PRINT N'dbo.ServiceUsageAlerts created';
END ELSE PRINT N'dbo.ServiceUsageAlerts exists';

IF OBJECT_ID(N'dbo.ServiceUsageState', N'U') IS NULL
BEGIN
 CREATE TABLE dbo.ServiceUsageState (
  Id tinyint NOT NULL CONSTRAINT PK_ServiceUsageState PRIMARY KEY CONSTRAINT CK_SUS_Single CHECK (Id = 1),
  StartTransactionId bigint NOT NULL,
  StartedAt datetime2(3) NOT NULL CONSTRAINT DF_SUS_StartedAt DEFAULT SYSUTCDATETIME());
 PRINT N'dbo.ServiceUsageState created';
END ELSE PRINT N'dbo.ServiceUsageState exists';
IF NOT EXISTS (SELECT 1 FROM dbo.ServiceUsageState WHERE Id = 1)
BEGIN
 INSERT dbo.ServiceUsageState(Id, StartTransactionId) SELECT 1, ISNULL(MAX(Id), 0) FROM dbo.PaymentTransactions;
 PRINT N'dbo.ServiceUsageState start row added';
END
COMMIT;
PRINT N'093-service-usage-ledger.sql: OK';
