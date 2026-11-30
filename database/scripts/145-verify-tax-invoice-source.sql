-- TAX-INVOICE-DOWNLOAD - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/079-tax-invoice-source.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
PRINT N'=== TAX INVOICE SOURCE VERIFY ===';
IF OBJECT_ID(N'dbo.CustomerTaxInvoices', N'U') IS NULL OR COL_LENGTH(N'dbo.CustomerTaxInvoices', N'Source') IS NULL
BEGIN
    PRINT N'INFO: dbo.CustomerTaxInvoices.Source does not exist';
    PRINT N'VERIFY_STATUS=NOT_APPLIED';
    RETURN;
END
DECLARE @fail int = 0;
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.CustomerTaxInvoices') AND name = N'Source' AND is_nullable = 0)
    PRINT N'PASS: Source column NOT NULL'; ELSE BEGIN PRINT N'FAIL: Source column nullable'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.DF_CTI_Source', N'D') IS NOT NULL AND OBJECT_ID(N'dbo.CK_CTI_Source', N'C') IS NOT NULL
    PRINT N'PASS: default and check constraint'; ELSE BEGIN PRINT N'FAIL: DF_CTI_Source or CK_CTI_Source missing'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
