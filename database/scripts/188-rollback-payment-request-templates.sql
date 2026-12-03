-- SERVICE-PACKAGES - ROLLBACK of migrations/101-payment-request-templates.sql.
-- Drops dbo.PaymentRequestTemplates (the companies' payment request templates and uploaded files are lost).
-- The customer portal reads this table: deploy the previous build before running this outside the dry-run.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.PaymentRequestTemplates', N'U') IS NOT NULL DROP TABLE dbo.PaymentRequestTemplates;
COMMIT;
PRINT N'188-rollback-payment-request-templates.sql: OK';
