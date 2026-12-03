-- CUSTOMER-PORTAL-FOUNDATION - selling service packages through T.A's Zalo OA (operator 2026-12-03). Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261203T005354Z-CDED0B.
--   dbo.CustomerProducts.ServicePackageId  T.A's product that sells a service package (dbo.ServicePackages): once its order
--                                          is paid, the buyer's Hóa đơn tự động account is found or created and the package
--                                          is activated on it.
--   dbo.PackageSaleActivations             one row per paid order handled (claimed before acting, so never twice): the
--                                          account used or created, the purchase numbers, the result.
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 097 (095 reserved; executed 2026-12-03 under the name 097, renumbered because 097 is SERVICE-PACKAGES).
-- Adds one nullable column and one table; no existing row changes. Idempotent.
-- Verify: database/scripts/181-verify-package-sale-activations.sql. Rollback: database/scripts/182-rollback-package-sale-activations.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
-- Equivalent required positive guard: DB_NAME() = 'TAPortalSys'. No USE statement.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.CustomerProducts', N'U') IS NULL OR OBJECT_ID(N'dbo.ServicePackages', N'U') IS NULL OR OBJECT_ID(N'dbo.CustomerOrders', N'U') IS NULL
 THROW 51001, 'Precondition failed: dbo.CustomerProducts / dbo.ServicePackages / dbo.CustomerOrders missing; no changes executed', 1;
IF COL_LENGTH(N'dbo.CustomerProducts', N'ServicePackageId') IS NULL
BEGIN
    ALTER TABLE dbo.CustomerProducts ADD ServicePackageId uniqueidentifier NULL
        CONSTRAINT FK_CustomerProducts_ServicePackage FOREIGN KEY REFERENCES dbo.ServicePackages(Id);
    PRINT N'dbo.CustomerProducts.ServicePackageId added';
END ELSE PRINT N'dbo.CustomerProducts.ServicePackageId exists';
IF OBJECT_ID(N'dbo.PackageSaleActivations', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.PackageSaleActivations (
        OrderId uniqueidentifier NOT NULL CONSTRAINT PK_PackageSaleActivations PRIMARY KEY,
        SellerCustomerId uniqueidentifier NOT NULL,
        BuyerCustomerId uniqueidentifier NULL,
        BuyerUserId uniqueidentifier NULL,
        AccountCreated bit NOT NULL CONSTRAINT DF_PSA_AccountCreated DEFAULT 0,
        Purchases nvarchar(400) NULL,
        Status varchar(20) NOT NULL,
        Note nvarchar(1000) NULL,
        CreatedAt datetime2(3) NOT NULL CONSTRAINT DF_PSA_CreatedAt DEFAULT SYSUTCDATETIME(),
        UpdatedAt datetime2(3) NULL,
        CONSTRAINT FK_PSA_Order FOREIGN KEY (OrderId) REFERENCES dbo.CustomerOrders(Id),
        CONSTRAINT FK_PSA_Seller FOREIGN KEY (SellerCustomerId) REFERENCES dbo.Customers(Id),
        CONSTRAINT FK_PSA_Buyer FOREIGN KEY (BuyerCustomerId) REFERENCES dbo.Customers(Id),
        CONSTRAINT CK_PSA_Status CHECK (Status IN ('CLAIMED','DONE','FAILED'))
    );
    PRINT N'dbo.PackageSaleActivations created';
END ELSE PRINT N'dbo.PackageSaleActivations exists';
COMMIT;
PRINT N'098-package-sale-activations.sql: OK';
