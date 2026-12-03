-- SERVICE-PACKAGES phase 7 (operator 2026-12-03: "Làm luôn phần 7"): payment request templates ("mẫu phiếu đề nghị thanh toán").
-- dbo.PaymentRequestTemplates: one row per template of a workspace. LIBRARY = a template of the built-in library (LibraryCode)
-- with the workspace's title, colour, texts and signer; CUSTOM = a template built from a file the company uploaded (Word, Excel
-- or PDF), stored as HTML with {{placeholders}} after the analysis, kept DRAFT until the company approves it (READY).
-- The plan's CustomTemplates limits the CUSTOM rows of a service account. Change SERVICE-PACKAGES-CHG-20261203T000013Z-19B013.
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 100-package-sale-requests.
-- Creates a new table only; no existing row changes. Idempotent.
-- Verify: database/scripts/187-verify-payment-request-templates.sql. Rollback: database/scripts/188-rollback-payment-request-templates.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
-- Equivalent required positive guard: DB_NAME() = 'TAPortalSys'. No USE statement.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF COL_LENGTH(N'dbo.Customers', N'ServiceAccountId') IS NULL
 THROW 51001, 'Precondition failed: migration 097 missing; no changes executed', 1;

IF OBJECT_ID(N'dbo.PaymentRequestTemplates', N'U') IS NULL
BEGIN
 CREATE TABLE dbo.PaymentRequestTemplates (
  Id uniqueidentifier NOT NULL CONSTRAINT PK_PaymentRequestTemplates PRIMARY KEY,
  CustomerId uniqueidentifier NOT NULL CONSTRAINT FK_PRQT_Customer REFERENCES dbo.Customers(Id),
  Name nvarchar(120) NOT NULL,
  Kind varchar(10) NOT NULL,
  LibraryCode varchar(30) NULL,
  Title nvarchar(150) NULL,
  AccentColor varchar(7) NULL,
  Intro nvarchar(1000) NULL,
  Footer nvarchar(1000) NULL,
  SignerTitle nvarchar(150) NULL,
  SignerName nvarchar(150) NULL,
  ShowLines bit NOT NULL CONSTRAINT DF_PRQT_ShowLines DEFAULT 1,
  Html nvarchar(max) NULL,
  SourceFileName nvarchar(260) NULL,
  SourceContentType varchar(120) NULL,
  SourceFile varbinary(max) NULL,
  Status varchar(10) NOT NULL CONSTRAINT DF_PRQT_Status DEFAULT 'READY',
  AnalysisNote nvarchar(2000) NULL,
  AiModel varchar(60) NULL,
  AiInputTokens int NULL,
  AiOutputTokens int NULL,
  AiCostUsd decimal(10,4) NULL,
  AnalyzedAt datetime2(3) NULL,
  IsDefault bit NOT NULL CONSTRAINT DF_PRQT_IsDefault DEFAULT 0,
  IsDeleted bit NOT NULL CONSTRAINT DF_PRQT_IsDeleted DEFAULT 0,
  CreatedAt datetime2(3) NOT NULL CONSTRAINT DF_PRQT_CreatedAt DEFAULT SYSUTCDATETIME(),
  CreatedBy uniqueidentifier NULL,
  UpdatedAt datetime2(3) NULL,
  UpdatedBy uniqueidentifier NULL,
  CONSTRAINT CK_PRQT_Kind CHECK (Kind IN ('LIBRARY','CUSTOM')),
  CONSTRAINT CK_PRQT_Status CHECK (Status IN ('DRAFT','READY','FAILED')),
  CONSTRAINT CK_PRQT_Library CHECK (Kind <> 'LIBRARY' OR LibraryCode IS NOT NULL));
 CREATE INDEX IX_PRQT_Customer ON dbo.PaymentRequestTemplates(CustomerId, IsDeleted);
 PRINT N'dbo.PaymentRequestTemplates created';
END ELSE PRINT N'dbo.PaymentRequestTemplates exists';

-- One default template per workspace (SQL Server 2008+ filtered index).
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_PRQT_Default' AND object_id = OBJECT_ID(N'dbo.PaymentRequestTemplates'))
BEGIN
 EXEC(N'CREATE UNIQUE INDEX UX_PRQT_Default ON dbo.PaymentRequestTemplates(CustomerId) WHERE IsDefault = 1 AND IsDeleted = 0');
 PRINT N'UX_PRQT_Default created';
END ELSE PRINT N'UX_PRQT_Default exists';

COMMIT;
PRINT N'101-payment-request-templates.sql: OK';
