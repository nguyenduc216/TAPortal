-- TAX-INVOICE-DOWNLOAD - rollback of migrations/079-tax-invoice-source.sql: removes dbo.CustomerTaxInvoices.Source.
-- Cash-register invoices downloaded after 079 stay as rows but are no longer told apart from ordinary invoices; delete them
-- by hand first if that matters. After it, 145-verify-tax-invoice-source.sql must print VERIFY_STATUS=NOT_APPLIED.
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.CK_CTI_Source', N'C') IS NOT NULL BEGIN ALTER TABLE dbo.CustomerTaxInvoices DROP CONSTRAINT CK_CTI_Source; PRINT N'CK_CTI_Source: dropped'; END
IF OBJECT_ID(N'dbo.DF_CTI_Source', N'D') IS NOT NULL BEGIN ALTER TABLE dbo.CustomerTaxInvoices DROP CONSTRAINT DF_CTI_Source; PRINT N'DF_CTI_Source: dropped'; END
IF COL_LENGTH(N'dbo.CustomerTaxInvoices', N'Source') IS NOT NULL BEGIN EXEC (N'ALTER TABLE dbo.CustomerTaxInvoices DROP COLUMN Source;'); PRINT N'dbo.CustomerTaxInvoices.Source: dropped'; END
COMMIT TRANSACTION;
PRINT N'146-rollback-tax-invoice-source: done';
