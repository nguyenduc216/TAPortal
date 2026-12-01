-- CUSTOMER-PORTAL-FOUNDATION - page guides marked as read (operator 2026-12-01): "Đánh dấu đã đọc, không hiển thị lại" is kept
-- for the account, so a guide never opens by itself again on any browser or device. The "?" button still replays it.
--   dbo.CustomerTourReads: one row per account and guide (no business data).
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 084.
-- Creates one new table; no existing object or row changes. Idempotent.
-- Verify: database/scripts/157-verify-customer-tour-reads.sql. Rollback: database/scripts/158-rollback-customer-tour-reads.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.CustomerTourReads', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.CustomerTourReads (
        UserId uniqueidentifier NOT NULL,
        TourId varchar(40) NOT NULL,
        ReadAt datetime2(3) NOT NULL CONSTRAINT DF_CustomerTourReads_ReadAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT PK_CustomerTourReads PRIMARY KEY (UserId, TourId)
    );
    PRINT N'dbo.CustomerTourReads created';
END ELSE PRINT N'dbo.CustomerTourReads exists';
COMMIT;
PRINT N'085-user-tour-reads.sql: OK';
