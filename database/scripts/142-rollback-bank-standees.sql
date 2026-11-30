-- CUSTOMER-PORTAL-FOUNDATION - ROLLBACK of migrations/077-bank-standees.sql.
-- Drops dbo.CustomerBankStandees: saved standee texts, colours and banners are lost (the standee page shows the defaults).
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.CustomerBankStandees', N'U') IS NOT NULL DROP TABLE dbo.CustomerBankStandees;
COMMIT;
PRINT N'142-rollback-bank-standees.sql: OK';
