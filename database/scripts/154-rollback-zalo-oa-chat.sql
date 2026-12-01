-- ZALO-MINI-APP - ROLLBACK of migrations/083-zalo-oa-chat.sql.
-- Drops the three Zalo OA chat tables (received webhook events, linked Zalo users, orders whose QR was sent in the chat).
-- Deploy the previous TAPortal.Webhooks first: the current one writes these tables.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.ZaloOaOrderSends', N'U') IS NOT NULL DROP TABLE dbo.ZaloOaOrderSends;
IF OBJECT_ID(N'dbo.ZaloOaUsers', N'U') IS NOT NULL DROP TABLE dbo.ZaloOaUsers;
IF OBJECT_ID(N'dbo.ZaloOaEvents', N'U') IS NOT NULL DROP TABLE dbo.ZaloOaEvents;
COMMIT;
PRINT N'154-rollback-zalo-oa-chat.sql: OK';
