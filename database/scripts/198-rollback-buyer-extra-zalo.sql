-- ZALO-MINI-APP - ROLLBACK of migrations/106-buyer-extra-zalo.sql.
-- Drops dbo.CustomerBuyers.ZaloPaymentPhones and ZaloInvoicePhones (their numbers are lost). Deploy the previous applications first: the current ones use them.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF COL_LENGTH(N'dbo.CustomerBuyers', N'ZaloInvoicePhones') IS NOT NULL ALTER TABLE dbo.CustomerBuyers DROP COLUMN ZaloInvoicePhones;
IF COL_LENGTH(N'dbo.CustomerBuyers', N'ZaloPaymentPhones') IS NOT NULL ALTER TABLE dbo.CustomerBuyers DROP COLUMN ZaloPaymentPhones;
COMMIT;
PRINT N'198-rollback-buyer-extra-zalo.sql: OK';
