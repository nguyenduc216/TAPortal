-- CUSTOMER-PORTAL-FOUNDATION - ROLLBACK of migrations/085-user-tour-reads.sql.
-- Drops dbo.CustomerTourReads (which page guides each account marked as read; guides then open by themselves again).
-- Deploy the previous TACustomerPortal.Web first: the current one reads and writes this table.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.CustomerTourReads', N'U') IS NOT NULL DROP TABLE dbo.CustomerTourReads;
COMMIT;
PRINT N'158-rollback-customer-tour-reads.sql: OK';
