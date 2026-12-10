-- ZALO-MINI-APP "Chỉ gửi qua ZNS" - ROLLBACK of migrations/108-zalo-zns-only.sql.
-- Drops dbo.Customers.ZaloZnsOnly and its default (the companies' choices are lost).
-- Deploy the previous applications first: the current ones use it.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.DF_Customers_ZaloZnsOnly', N'D') IS NOT NULL ALTER TABLE dbo.Customers DROP CONSTRAINT DF_Customers_ZaloZnsOnly;
IF COL_LENGTH(N'dbo.Customers', N'ZaloZnsOnly') IS NOT NULL ALTER TABLE dbo.Customers DROP COLUMN ZaloZnsOnly;
COMMIT;
PRINT N'202-rollback-zalo-zns-only.sql: OK';
