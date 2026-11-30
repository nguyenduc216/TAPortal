-- TAX-INVOICE-DOWNLOAD - Cash-register invoices (operator 2026-12-01: "làm luôn cả hóa đơn máy tính tiền").
--   dbo.CustomerTaxInvoices + Source: QUERY = ordinary e-invoice (/query), SCO = invoice from a cash register (/sco-query);
--   the XML of each invoice is fetched from the same family. Rows downloaded before this migration are ordinary invoices,
--   so the new NOT NULL column takes the default QUERY for them.
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 078.
-- New column with a default and a check constraint; no existing value is changed. Idempotent.
-- Verify: database/scripts/145-verify-tax-invoice-source.sql. Rollback: database/scripts/146-rollback-tax-invoice-source.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.CustomerTaxInvoices', N'U') IS NULL
 THROW 51001, 'Precondition failed: dbo.CustomerTaxInvoices missing (run 078 first)', 1;
IF COL_LENGTH(N'dbo.CustomerTaxInvoices', N'Source') IS NULL
BEGIN
    ALTER TABLE dbo.CustomerTaxInvoices ADD Source varchar(10) NOT NULL CONSTRAINT DF_CTI_Source DEFAULT 'QUERY';
    PRINT N'dbo.CustomerTaxInvoices.Source: added';
END ELSE PRINT N'dbo.CustomerTaxInvoices.Source exists';
IF OBJECT_ID(N'dbo.CK_CTI_Source', N'C') IS NULL
BEGIN
    EXEC (N'ALTER TABLE dbo.CustomerTaxInvoices ADD CONSTRAINT CK_CTI_Source CHECK (Source IN (''QUERY'', ''SCO''));');
    PRINT N'CK_CTI_Source: added';
END
COMMIT TRANSACTION;
PRINT N'079-tax-invoice-source.sql: OK';
