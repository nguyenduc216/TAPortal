-- CUSTOMER-PORTAL-FOUNDATION - sign-in name chosen on a package's sale page (operator 2026-12-03). Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261203T005354Z-CDED0B.
--   dbo.PackageSaleRequests  per order of a product that sells a Hóa đơn tự động package: the sign-in name the buyer chose
--                            on the sale page; the account made after payment (PackageSaleActivator) uses it when free.
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 099.
-- Creates one table; no existing row changes. Idempotent.
-- Verify: database/scripts/185-verify-package-sale-requests.sql. Rollback: database/scripts/186-rollback-package-sale-requests.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
-- Equivalent required positive guard: DB_NAME() = 'TAPortalSys'. No USE statement.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.CustomerOrders', N'U') IS NULL
 THROW 51001, 'Precondition failed: dbo.CustomerOrders missing; no changes executed', 1;
IF OBJECT_ID(N'dbo.PackageSaleRequests', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.PackageSaleRequests (
        OrderId uniqueidentifier NOT NULL CONSTRAINT PK_PackageSaleRequests PRIMARY KEY,
        Username varchar(100) NOT NULL,
        CreatedAt datetime2(3) NOT NULL CONSTRAINT DF_PSR_CreatedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_PSR_Order FOREIGN KEY (OrderId) REFERENCES dbo.CustomerOrders(Id)
    );
    PRINT N'dbo.PackageSaleRequests created';
END ELSE PRINT N'dbo.PackageSaleRequests exists';
COMMIT;
PRINT N'100-package-sale-requests.sql: OK';
