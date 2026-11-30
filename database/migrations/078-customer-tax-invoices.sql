-- TAX-INVOICE-DOWNLOAD - Per-customer download and check of e-invoices from hoadondientu.gdt.gov.vn (operator
-- 2026-11-30: "tool tải hóa đơn đầu vào/đầu ra từ trang thuế", "ở TA Portal sẽ đi theo từng khách hàng", "phân hệ kiểm
-- tra và tải riêng"). Staff log in with the customer's EINVOICE_PORTAL account (dbo.CustomerSystemAccounts) and type the
-- CAPTCHA themselves; the invoices found are stored per customer.
--   dbo.CustomerTaxInvoices: one row per invoice and direction (SOLD = bán ra, PURCHASE = mua vào) of a customer, with
--     the list data from GDT and, once downloaded, the original XML.
--   dbo.CustomerTaxInvoiceSyncs: one row per download run (period, who, counts, result).
--   dbo.Permissions + TAXINVOICES.VIEW, TAXINVOICES.SYNC (granted to SYS_ADMIN; other roles get them on Vai trò & phân quyền).
-- Rows it inserts carry CreatedBy = 'A0000078-0000-4000-8000-000000000078' (marker) so the rollback removes exactly them.
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 077.
-- New tables and permission rows only; no existing row is changed. Idempotent.
-- Verify: database/scripts/143-verify-customer-tax-invoices.sql. Rollback: database/scripts/144-rollback-customer-tax-invoices.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.Customers', N'U') IS NULL OR OBJECT_ID(N'dbo.Permissions', N'U') IS NULL OR OBJECT_ID(N'dbo.RolePermissions', N'U') IS NULL OR OBJECT_ID(N'dbo.Roles', N'U') IS NULL
 THROW 51001, 'Precondition failed: dbo.Customers, dbo.Permissions, dbo.RolePermissions or dbo.Roles missing', 1;
DECLARE @SysAdmin uniqueidentifier = (SELECT TOP 1 Id FROM dbo.Roles WHERE Code = 'SYS_ADMIN' AND IsDeleted = 0);
IF @SysAdmin IS NULL
 THROW 51001, 'Precondition failed: role SYS_ADMIN missing', 1;
DECLARE @Marker uniqueidentifier = 'A0000078-0000-4000-8000-000000000078';

IF OBJECT_ID(N'dbo.CustomerTaxInvoices', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.CustomerTaxInvoices (
        Id uniqueidentifier NOT NULL CONSTRAINT PK_CustomerTaxInvoices PRIMARY KEY NONCLUSTERED DEFAULT NEWSEQUENTIALID(),
        CustomerId uniqueidentifier NOT NULL CONSTRAINT FK_CTI_Customer REFERENCES dbo.Customers(Id),
        Direction varchar(10) NOT NULL,
        SellerTaxCode varchar(20) NOT NULL,
        SellerName nvarchar(400) NULL,
        BuyerTaxCode varchar(20) NULL,
        BuyerName nvarchar(400) NULL,
        TemplateCode varchar(10) NOT NULL,
        Series varchar(20) NOT NULL,
        Number varchar(20) NOT NULL,
        InvoiceDate date NOT NULL,
        AmountBeforeTax decimal(19,4) NULL,
        TaxAmount decimal(19,4) NULL,
        TotalAmount decimal(19,4) NULL,
        Currency varchar(10) NULL,
        Status int NULL,
        ProcessStatus int NULL,
        RawJson nvarchar(max) NULL,
        XmlContent varbinary(max) NULL,
        XmlFileName nvarchar(200) NULL,
        XmlDownloadedAt datetime2(3) NULL,
        XmlError nvarchar(400) NULL,
        FirstSyncedAt datetime2(3) NOT NULL CONSTRAINT DF_CTI_FirstSyncedAt DEFAULT SYSUTCDATETIME(),
        LastSyncedAt datetime2(3) NOT NULL CONSTRAINT DF_CTI_LastSyncedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT UQ_CTI_Invoice UNIQUE CLUSTERED (CustomerId, Direction, SellerTaxCode, TemplateCode, Series, Number),
        CONSTRAINT CK_CTI_Direction CHECK (Direction IN ('SOLD', 'PURCHASE'))
    );
    CREATE INDEX IX_CTI_CustomerDate ON dbo.CustomerTaxInvoices(CustomerId, InvoiceDate) INCLUDE (Direction, Status, ProcessStatus);
    PRINT N'dbo.CustomerTaxInvoices created';
END ELSE PRINT N'dbo.CustomerTaxInvoices exists';

IF OBJECT_ID(N'dbo.CustomerTaxInvoiceSyncs', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.CustomerTaxInvoiceSyncs (
        Id uniqueidentifier NOT NULL CONSTRAINT PK_CustomerTaxInvoiceSyncs PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
        CustomerId uniqueidentifier NOT NULL CONSTRAINT FK_CTIS_Customer REFERENCES dbo.Customers(Id),
        FromDate date NOT NULL,
        ToDate date NOT NULL,
        Directions varchar(20) NOT NULL,
        StartedAt datetime2(3) NOT NULL CONSTRAINT DF_CTIS_StartedAt DEFAULT SYSUTCDATETIME(),
        FinishedAt datetime2(3) NULL,
        Status varchar(20) NOT NULL CONSTRAINT DF_CTIS_Status DEFAULT 'RUNNING',
        ReceivedCount int NOT NULL CONSTRAINT DF_CTIS_Received DEFAULT 0,
        NewCount int NOT NULL CONSTRAINT DF_CTIS_New DEFAULT 0,
        XmlCount int NOT NULL CONSTRAINT DF_CTIS_Xml DEFAULT 0,
        Message nvarchar(1000) NULL,
        ActorId uniqueidentifier NOT NULL,
        CONSTRAINT CK_CTIS_Status CHECK (Status IN ('RUNNING', 'SUCCEEDED', 'PARTIAL', 'FAILED'))
    );
    CREATE INDEX IX_CTIS_Customer ON dbo.CustomerTaxInvoiceSyncs(CustomerId, StartedAt DESC);
    PRINT N'dbo.CustomerTaxInvoiceSyncs created';
END ELSE PRINT N'dbo.CustomerTaxInvoiceSyncs exists';

IF NOT EXISTS (SELECT 1 FROM dbo.Permissions WHERE Code = 'TAXINVOICES.VIEW' AND IsDeleted = 0)
BEGIN
    INSERT dbo.Permissions (Id, Code, Name, ModuleCode, FunctionCode, ActionCode, Description, IsSystem, IsActive, CreatedBy)
    VALUES (NEWID(), 'TAXINVOICES.VIEW', N'View the e-invoices downloaded from the tax portal and their XML', 'TAXINVOICES', 'INVOICES', 'VIEW', N'TAPortal Admin (migration 078)', 1, 1, @Marker);
    PRINT N'dbo.Permissions: TAXINVOICES.VIEW inserted';
END
IF NOT EXISTS (SELECT 1 FROM dbo.Permissions WHERE Code = 'TAXINVOICES.SYNC' AND IsDeleted = 0)
BEGIN
    INSERT dbo.Permissions (Id, Code, Name, ModuleCode, FunctionCode, ActionCode, Description, IsSystem, IsActive, CreatedBy)
    VALUES (NEWID(), 'TAXINVOICES.SYNC', N'Log in to the tax portal with the customer account and download invoices', 'TAXINVOICES', 'INVOICES', 'SYNC', N'TAPortal Admin (migration 078)', 1, 1, @Marker);
    PRINT N'dbo.Permissions: TAXINVOICES.SYNC inserted';
END
INSERT dbo.RolePermissions (RoleId, PermissionId, CreatedBy)
SELECT @SysAdmin, p.Id, @Marker FROM dbo.Permissions p
WHERE p.Code IN ('TAXINVOICES.VIEW', 'TAXINVOICES.SYNC') AND p.IsDeleted = 0
  AND NOT EXISTS (SELECT 1 FROM dbo.RolePermissions rp WHERE rp.RoleId = @SysAdmin AND rp.PermissionId = p.Id);
PRINT N'INFO: SYS_ADMIN grants inserted = ' + CAST(@@ROWCOUNT AS nvarchar(10));
COMMIT TRANSACTION;
PRINT N'078-customer-tax-invoices.sql: OK';
