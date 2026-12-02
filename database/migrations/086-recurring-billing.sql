-- CUSTOMER-PORTAL-FOUNDATION - "Thu định kỳ" (operator 2026-12-02): a table of buyers billed every month (fee, membership),
-- each with its amount, transfer description and sending day; every month the seller reviews the table, makes the month's
-- QRs and sends them by Zalo, with the send status kept per buyer and month. Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261202T043659Z-589F91.
--   dbo.CustomerRecurringPlans  one buyer's monthly plan ("thẻ"): amount (VAT included), description template with
--                               {thang}/{nam}, tax rate, sending day; paused instead of deleted.
--   dbo.CustomerRecurringRuns   one plan in one month (Period = yyyyMM): the order made for it, what was billed, the Zalo send
--                               status, and whether a buyer still owing money is billed for this month anyway.
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 085.
-- Creates two new tables; no existing object or row changes. Idempotent.
-- Verify: database/scripts/159-verify-recurring-billing.sql. Rollback: database/scripts/160-rollback-recurring-billing.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
-- Equivalent required positive guard: DB_NAME() = 'TAPortalSys'. No USE statement.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.Customers', N'U') IS NULL OR OBJECT_ID(N'dbo.CustomerBuyers', N'U') IS NULL OR OBJECT_ID(N'dbo.CustomerOrders', N'U') IS NULL
 THROW 51001, 'Precondition failed: dbo.Customers, CustomerBuyers or CustomerOrders missing', 1;

IF OBJECT_ID(N'dbo.CustomerRecurringPlans', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.CustomerRecurringPlans (
        Id uniqueidentifier NOT NULL CONSTRAINT PK_CustomerRecurringPlans PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
        CustomerId uniqueidentifier NOT NULL CONSTRAINT FK_CRP_Customer REFERENCES dbo.Customers(Id),
        ContactId uniqueidentifier NOT NULL CONSTRAINT FK_CRP_Contact REFERENCES dbo.CustomerBuyers(Id),
        Content nvarchar(200) NOT NULL,
        Amount decimal(18,0) NOT NULL,
        TaxRateCode varchar(5) NOT NULL,
        SendDay tinyint NOT NULL,
        IsActive bit NOT NULL CONSTRAINT DF_CRP_Active DEFAULT 1,
        CreatedAt datetime2(3) NOT NULL CONSTRAINT DF_CRP_CreatedAt DEFAULT SYSUTCDATETIME(),
        CreatedBy uniqueidentifier NULL,
        UpdatedAt datetime2(3) NULL,
        UpdatedBy uniqueidentifier NULL,
        CONSTRAINT CK_CRP_Amount CHECK (Amount > 0),
        CONSTRAINT CK_CRP_Day CHECK (SendDay BETWEEN 1 AND 31)
    );
    CREATE INDEX IX_CRP_Customer ON dbo.CustomerRecurringPlans(CustomerId, IsActive);
    PRINT N'dbo.CustomerRecurringPlans created';
END ELSE PRINT N'dbo.CustomerRecurringPlans exists';

IF OBJECT_ID(N'dbo.CustomerRecurringRuns', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.CustomerRecurringRuns (
        Id uniqueidentifier NOT NULL CONSTRAINT PK_CustomerRecurringRuns PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
        CustomerId uniqueidentifier NOT NULL CONSTRAINT FK_CRR_Customer REFERENCES dbo.Customers(Id),
        PlanId uniqueidentifier NOT NULL CONSTRAINT FK_CRR_Plan REFERENCES dbo.CustomerRecurringPlans(Id),
        Period int NOT NULL,
        OrderId uniqueidentifier NULL CONSTRAINT FK_CRR_Order REFERENCES dbo.CustomerOrders(Id),
        BillDespiteDebt bit NOT NULL CONSTRAINT DF_CRR_Despite DEFAULT 0,
        SendStatus varchar(10) NOT NULL CONSTRAINT DF_CRR_Send DEFAULT 'NONE',
        SendCount int NOT NULL CONSTRAINT DF_CRR_SendCount DEFAULT 0,
        SentAt datetime2(3) NULL,
        SendError nvarchar(500) NULL,
        CreatedAt datetime2(3) NOT NULL CONSTRAINT DF_CRR_CreatedAt DEFAULT SYSUTCDATETIME(),
        UpdatedAt datetime2(3) NULL,
        UpdatedBy uniqueidentifier NULL,
        CONSTRAINT CK_CRR_Period CHECK (Period BETWEEN 200001 AND 999912 AND Period % 100 BETWEEN 1 AND 12),
        CONSTRAINT CK_CRR_Send CHECK (SendStatus IN ('NONE','SENT','FAILED'))
    );
    CREATE UNIQUE INDEX UX_CRR_Plan_Period ON dbo.CustomerRecurringRuns(PlanId, Period);
    CREATE INDEX IX_CRR_Customer_Period ON dbo.CustomerRecurringRuns(CustomerId, Period);
    PRINT N'dbo.CustomerRecurringRuns created';
END ELSE PRINT N'dbo.CustomerRecurringRuns exists';
COMMIT;
PRINT N'086-recurring-billing.sql: OK';
