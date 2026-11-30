-- TAX-INVOICE-DOWNLOAD - rollback of migrations/078-customer-tax-invoices.sql: drops dbo.CustomerTaxInvoices and
-- dbo.CustomerTaxInvoiceSyncs (invoices downloaded after 078 are lost; they can be downloaded again from the tax portal)
-- and removes the permission rows the migration inserted (marker A0000078-...) with every role grant of them.
-- After it, 143-verify-customer-tax-invoices.sql must print VERIFY_STATUS=NOT_APPLIED.
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @Marker uniqueidentifier = 'A0000078-0000-4000-8000-000000000078';
IF OBJECT_ID(N'dbo.CustomerTaxInvoices', N'U') IS NOT NULL BEGIN DROP TABLE dbo.CustomerTaxInvoices; PRINT N'dbo.CustomerTaxInvoices: dropped'; END
IF OBJECT_ID(N'dbo.CustomerTaxInvoiceSyncs', N'U') IS NOT NULL BEGIN DROP TABLE dbo.CustomerTaxInvoiceSyncs; PRINT N'dbo.CustomerTaxInvoiceSyncs: dropped'; END
DELETE rp FROM dbo.RolePermissions rp JOIN dbo.Permissions p ON p.Id = rp.PermissionId WHERE p.Code IN ('TAXINVOICES.VIEW', 'TAXINVOICES.SYNC') AND p.CreatedBy = @Marker;
PRINT N'INFO: role grants removed = ' + CAST(@@ROWCOUNT AS nvarchar(10));
DELETE FROM dbo.Permissions WHERE Code IN ('TAXINVOICES.VIEW', 'TAXINVOICES.SYNC') AND CreatedBy = @Marker;
PRINT N'INFO: permission rows removed = ' + CAST(@@ROWCOUNT AS nvarchar(10));
COMMIT TRANSACTION;
PRINT N'144-rollback-customer-tax-invoices: done';
