-- SERVICE-PACKAGES phase 6 (operator 2026-12-03: "Làm tiếp GĐ 6"): webhooks (plans with HasWebhook) and API keys (plans with
-- HasApi) for the companies. dbo.CustomerWebhooks: one HTTPS endpoint per workspace with its signing secret (protected like
-- the notification secrets). dbo.CustomerWebhookDeliveries: one delivery per event (unique EventKey), retried with backoff.
-- dbo.CustomerApiKeys: API keys stored as SHA-256 hashes (the key is shown once). Change SERVICE-PACKAGES-CHG-20261203T000013Z-19B013.
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 098-package-sale-activations.
-- Creates new tables only; no existing row changes. Idempotent.
-- Verify: database/scripts/183-verify-customer-webhooks-and-api.sql. Rollback: database/scripts/184-rollback-customer-webhooks-and-api.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
-- Equivalent required positive guard: DB_NAME() = 'TAPortalSys'. No USE statement.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF COL_LENGTH(N'dbo.Customers', N'ServiceAccountId') IS NULL OR OBJECT_ID(N'dbo.PaymentTransactions', N'U') IS NULL
 THROW 51001, 'Precondition failed: migrations 019/097 missing; no changes executed', 1;

IF OBJECT_ID(N'dbo.CustomerWebhooks', N'U') IS NULL
BEGIN
 CREATE TABLE dbo.CustomerWebhooks (
  CustomerId uniqueidentifier NOT NULL CONSTRAINT PK_CustomerWebhooks PRIMARY KEY CONSTRAINT FK_CWH_Customer REFERENCES dbo.Customers(Id),
  Url nvarchar(500) NOT NULL,
  Secret varbinary(max) NOT NULL,
  IsEnabled bit NOT NULL CONSTRAINT DF_CWH_Enabled DEFAULT 1,
  EnabledAt datetime2(3) NOT NULL CONSTRAINT DF_CWH_EnabledAt DEFAULT SYSUTCDATETIME(),
  CreatedAt datetime2(3) NOT NULL CONSTRAINT DF_CWH_CreatedAt DEFAULT SYSUTCDATETIME(),
  UpdatedAt datetime2(3) NULL,
  UpdatedBy uniqueidentifier NULL);
 PRINT N'dbo.CustomerWebhooks created';
END ELSE PRINT N'dbo.CustomerWebhooks exists';

IF OBJECT_ID(N'dbo.CustomerWebhookDeliveries', N'U') IS NULL
BEGIN
 CREATE TABLE dbo.CustomerWebhookDeliveries (
  Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_CustomerWebhookDeliveries PRIMARY KEY,
  CustomerId uniqueidentifier NOT NULL CONSTRAINT FK_CWD_Customer REFERENCES dbo.Customers(Id),
  EventKey varchar(100) NOT NULL CONSTRAINT UQ_CWD_EventKey UNIQUE,
  EventType varchar(40) NOT NULL,
  Payload nvarchar(max) NOT NULL,
  Status varchar(20) NOT NULL CONSTRAINT DF_CWD_Status DEFAULT 'PENDING',
  Attempts int NOT NULL CONSTRAINT DF_CWD_Attempts DEFAULT 0,
  NextAttemptAt datetime2(3) NOT NULL CONSTRAINT DF_CWD_Next DEFAULT SYSUTCDATETIME(),
  LastStatusCode int NULL,
  LastError nvarchar(300) NULL,
  CreatedAt datetime2(3) NOT NULL CONSTRAINT DF_CWD_CreatedAt DEFAULT SYSUTCDATETIME(),
  SentAt datetime2(3) NULL,
  CONSTRAINT CK_CWD_Status CHECK (Status IN ('PENDING','SENT','FAILED')));
 CREATE INDEX IX_CWD_Due ON dbo.CustomerWebhookDeliveries(Status, NextAttemptAt);
 CREATE INDEX IX_CWD_Customer ON dbo.CustomerWebhookDeliveries(CustomerId, Id);
 PRINT N'dbo.CustomerWebhookDeliveries created';
END ELSE PRINT N'dbo.CustomerWebhookDeliveries exists';

IF OBJECT_ID(N'dbo.CustomerApiKeys', N'U') IS NULL
BEGIN
 CREATE TABLE dbo.CustomerApiKeys (
  Id uniqueidentifier NOT NULL CONSTRAINT PK_CustomerApiKeys PRIMARY KEY,
  CustomerId uniqueidentifier NOT NULL CONSTRAINT FK_CAK_Customer REFERENCES dbo.Customers(Id),
  Name nvarchar(100) NOT NULL,
  Prefix varchar(16) NOT NULL,
  KeyHash varbinary(32) NOT NULL CONSTRAINT UQ_CAK_Hash UNIQUE,
  CreatedAt datetime2(3) NOT NULL CONSTRAINT DF_CAK_CreatedAt DEFAULT SYSUTCDATETIME(),
  CreatedBy uniqueidentifier NOT NULL,
  LastUsedAt datetime2(3) NULL,
  RevokedAt datetime2(3) NULL,
  RevokedBy uniqueidentifier NULL);
 CREATE INDEX IX_CAK_Customer ON dbo.CustomerApiKeys(CustomerId);
 PRINT N'dbo.CustomerApiKeys created';
END ELSE PRINT N'dbo.CustomerApiKeys exists';
COMMIT;
PRINT N'099-customer-webhooks-and-api.sql: OK';
