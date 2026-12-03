-- CUSTOMER-PORTAL-FOUNDATION - T.A customer list sync (operator 2026-12-03). Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261203T005354Z-CDED0B.
--   dbo.CustomerBuyers.LinkedCustomerId  for the buyers of T.A's own account on Hóa đơn tự động: the T.A Portal customer
--                                        (dbo.Customers) the buyer is kept in step with, both ways. NULL for every other seller.
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 101.
-- Adds one nullable column and one filtered unique index; no existing row changes. Idempotent.
-- Verify: database/scripts/189-verify-ta-customer-links.sql. Rollback: database/scripts/190-rollback-ta-customer-links.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
-- Equivalent required positive guard: DB_NAME() = 'TAPortalSys'. No USE statement.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.CustomerBuyers', N'U') IS NULL OR OBJECT_ID(N'dbo.Customers', N'U') IS NULL
 THROW 51001, 'Precondition failed: dbo.CustomerBuyers or dbo.Customers missing; no changes executed', 1;
IF COL_LENGTH(N'dbo.CustomerBuyers', N'LinkedCustomerId') IS NULL
BEGIN
    ALTER TABLE dbo.CustomerBuyers ADD LinkedCustomerId uniqueidentifier NULL
        CONSTRAINT FK_CB_LinkedCustomer REFERENCES dbo.Customers(Id);
    PRINT N'dbo.CustomerBuyers.LinkedCustomerId added';
END ELSE PRINT N'dbo.CustomerBuyers.LinkedCustomerId exists';
COMMIT;
-- Filtered index in its own batch: the column must exist when the statement compiles.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.CustomerBuyers') AND name = N'UX_CB_Customer_Linked')
BEGIN
    EXEC(N'CREATE UNIQUE INDEX UX_CB_Customer_Linked ON dbo.CustomerBuyers(CustomerId, LinkedCustomerId) WHERE LinkedCustomerId IS NOT NULL AND IsDeleted = 0;');
    PRINT N'UX_CB_Customer_Linked created';
END ELSE PRINT N'UX_CB_Customer_Linked exists';
PRINT N'102-ta-customer-links.sql: OK';
