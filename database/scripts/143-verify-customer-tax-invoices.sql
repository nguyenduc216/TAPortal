-- TAX-INVOICE-DOWNLOAD - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/078-customer-tax-invoices.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
PRINT N'=== CUSTOMER TAX INVOICES VERIFY ===';
DECLARE @Marker uniqueidentifier = 'A0000078-0000-4000-8000-000000000078';
IF OBJECT_ID(N'dbo.CustomerTaxInvoices', N'U') IS NULL AND OBJECT_ID(N'dbo.CustomerTaxInvoiceSyncs', N'U') IS NULL
   AND NOT EXISTS (SELECT 1 FROM dbo.Permissions WHERE Code IN ('TAXINVOICES.VIEW', 'TAXINVOICES.SYNC') AND IsDeleted = 0)
BEGIN
    PRINT N'INFO: tables and permissions do not exist';
    PRINT N'VERIFY_STATUS=NOT_APPLIED';
    RETURN;
END
DECLARE @fail int = 0;
IF OBJECT_ID(N'dbo.CustomerTaxInvoices', N'U') IS NOT NULL
        AND COL_LENGTH(N'dbo.CustomerTaxInvoices', N'Direction') IS NOT NULL AND COL_LENGTH(N'dbo.CustomerTaxInvoices', N'SellerTaxCode') IS NOT NULL
        AND COL_LENGTH(N'dbo.CustomerTaxInvoices', N'TemplateCode') IS NOT NULL AND COL_LENGTH(N'dbo.CustomerTaxInvoices', N'Series') IS NOT NULL
        AND COL_LENGTH(N'dbo.CustomerTaxInvoices', N'Number') IS NOT NULL AND COL_LENGTH(N'dbo.CustomerTaxInvoices', N'InvoiceDate') IS NOT NULL
        AND COL_LENGTH(N'dbo.CustomerTaxInvoices', N'Status') IS NOT NULL AND COL_LENGTH(N'dbo.CustomerTaxInvoices', N'ProcessStatus') IS NOT NULL
        AND COL_LENGTH(N'dbo.CustomerTaxInvoices', N'XmlContent') IS NOT NULL AND COL_LENGTH(N'dbo.CustomerTaxInvoices', N'XmlError') IS NOT NULL
        AND COL_LENGTH(N'dbo.CustomerTaxInvoices', N'LastSyncedAt') IS NOT NULL
    PRINT N'PASS: dbo.CustomerTaxInvoices columns'; ELSE BEGIN PRINT N'FAIL: dbo.CustomerTaxInvoices missing or incomplete'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.UQ_CTI_Invoice', N'UQ') IS NOT NULL AND OBJECT_ID(N'dbo.FK_CTI_Customer', N'F') IS NOT NULL AND OBJECT_ID(N'dbo.CK_CTI_Direction', N'C') IS NOT NULL
    PRINT N'PASS: invoice key, customer FK, direction check'; ELSE BEGIN PRINT N'FAIL: UQ_CTI_Invoice, FK_CTI_Customer or CK_CTI_Direction missing'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.CustomerTaxInvoiceSyncs', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.CustomerTaxInvoiceSyncs', N'ActorId') IS NOT NULL
        AND COL_LENGTH(N'dbo.CustomerTaxInvoiceSyncs', N'XmlCount') IS NOT NULL AND OBJECT_ID(N'dbo.FK_CTIS_Customer', N'F') IS NOT NULL
    PRINT N'PASS: dbo.CustomerTaxInvoiceSyncs'; ELSE BEGIN PRINT N'FAIL: dbo.CustomerTaxInvoiceSyncs missing or incomplete'; SET @fail += 1; END
IF EXISTS (SELECT 1 FROM dbo.Permissions WHERE Code = 'TAXINVOICES.VIEW' AND IsDeleted = 0)
    PRINT N'PASS: permission (''TAXINVOICES.VIEW'')'; ELSE BEGIN PRINT N'FAIL: permission (''TAXINVOICES.VIEW'') missing'; SET @fail += 1; END
IF EXISTS (SELECT 1 FROM dbo.Permissions WHERE Code = 'TAXINVOICES.SYNC' AND IsDeleted = 0)
    PRINT N'PASS: permission (''TAXINVOICES.SYNC'')'; ELSE BEGIN PRINT N'FAIL: permission (''TAXINVOICES.SYNC'') missing'; SET @fail += 1; END
IF (SELECT COUNT(*) FROM dbo.RolePermissions rp JOIN dbo.Permissions p ON p.Id = rp.PermissionId JOIN dbo.Roles r ON r.Id = rp.RoleId
    WHERE r.Code = 'SYS_ADMIN' AND p.Code IN ('TAXINVOICES.VIEW', 'TAXINVOICES.SYNC') AND p.IsDeleted = 0) = 2
    PRINT N'PASS: SYS_ADMIN holds both permissions'; ELSE BEGIN PRINT N'FAIL: SYS_ADMIN grants missing'; SET @fail += 1; END
PRINT N'INFO: marker ' + CAST(@Marker AS nvarchar(36));
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
