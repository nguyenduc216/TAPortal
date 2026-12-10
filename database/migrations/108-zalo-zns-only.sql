-- ZALO-MINI-APP - "Chỉ gửi qua ZNS" per company (operator 2026-12-10). Change ZALO-MINI-APP-CHG-20261210T081830Z-C55781.
--   dbo.Customers.ZaloZnsOnly  1: messages to the company's buyers (payment request, e-invoice, draft e-invoice) go by ZNS
--                              first, skipping the free Zalo OA chat; the chat is used only when the ZNS cannot be sent.
--                              0: the chat first when the buyer interacted with the OA in the last 7 days, ZNS otherwise.
--   Default 1 for every company, existing ones included (operator: "mặc định là sẽ tick chỉ sử dụng ZNS ở tất cả các tài khoản").
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 107.
-- Adds one NOT NULL column with a default (existing rows take 1); no other row changes. Idempotent.
-- Verify: database/scripts/201-verify-zalo-zns-only.sql. Rollback: database/scripts/202-rollback-zalo-zns-only.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
-- Equivalent required positive guard: DB_NAME() = 'TAPortalSys'. No USE statement.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.Customers', N'U') IS NULL
 THROW 51001, 'Precondition failed: dbo.Customers missing; no changes executed', 1;
IF COL_LENGTH(N'dbo.Customers', N'ZaloZnsOnly') IS NULL
BEGIN
    ALTER TABLE dbo.Customers ADD ZaloZnsOnly bit NOT NULL CONSTRAINT DF_Customers_ZaloZnsOnly DEFAULT (1);
    PRINT N'dbo.Customers.ZaloZnsOnly added (default 1)';
END ELSE PRINT N'dbo.Customers.ZaloZnsOnly exists';
COMMIT;
PRINT N'108-zalo-zns-only.sql: OK';
