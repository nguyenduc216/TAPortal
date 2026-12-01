-- ZALO-MINI-APP - Zalo OA chat with the buyer (operator 2026-12-01): a buyer who sends T.A's OA an order code gets the order's
-- QR picture in the chat, and later orders to the same phone send the QR there while Zalo still allows it (7 days).
--   dbo.ZaloOaEvents     webhook events received from Zalo (inbox; processed by the webhook site's worker).
--   dbo.ZaloOaUsers      one row per Zalo user of the OA: last interaction and the buyer phone it was linked to.
--   dbo.ZaloOaOrderSends one row per order whose QR was sent in the chat (never twice).
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 082.
-- Creates three new tables; no existing object or row changes. Idempotent.
-- Verify: database/scripts/153-verify-zalo-oa-chat.sql. Rollback: database/scripts/154-rollback-zalo-oa-chat.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.CustomerOrders', N'U') IS NULL
 THROW 51001, 'Precondition failed: dbo.CustomerOrders missing; no changes executed', 1;
IF OBJECT_ID(N'dbo.ZaloOaEvents', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ZaloOaEvents (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_ZaloOaEvents PRIMARY KEY,
        EventName varchar(60) NOT NULL,
        UserId varchar(40) NULL,
        MessageId varchar(80) NULL,
        Text nvarchar(2000) NULL,
        ReceivedAt datetime2(3) NOT NULL CONSTRAINT DF_ZaloOaEvents_ReceivedAt DEFAULT SYSUTCDATETIME(),
        ProcessedAt datetime2(3) NULL,
        Result nvarchar(500) NULL
    );
    -- Zalo retries a webhook it did not get 200 for: the same message is stored once.
    CREATE UNIQUE INDEX UX_ZaloOaEvents_MessageId ON dbo.ZaloOaEvents(MessageId) WHERE MessageId IS NOT NULL;
    CREATE INDEX IX_ZaloOaEvents_Pending ON dbo.ZaloOaEvents(Id) WHERE ProcessedAt IS NULL;
    PRINT N'dbo.ZaloOaEvents created';
END ELSE PRINT N'dbo.ZaloOaEvents exists';
IF OBJECT_ID(N'dbo.ZaloOaUsers', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ZaloOaUsers (
        UserId varchar(40) NOT NULL CONSTRAINT PK_ZaloOaUsers PRIMARY KEY,
        Phone varchar(20) NULL,
        LastInteractionAt datetime2(3) NOT NULL,
        LinkedAt datetime2(3) NULL,
        CreatedAt datetime2(3) NOT NULL CONSTRAINT DF_ZaloOaUsers_CreatedAt DEFAULT SYSUTCDATETIME()
    );
    CREATE INDEX IX_ZaloOaUsers_Phone ON dbo.ZaloOaUsers(Phone) WHERE Phone IS NOT NULL;
    PRINT N'dbo.ZaloOaUsers created';
END ELSE PRINT N'dbo.ZaloOaUsers exists';
IF OBJECT_ID(N'dbo.ZaloOaOrderSends', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ZaloOaOrderSends (
        OrderId uniqueidentifier NOT NULL CONSTRAINT PK_ZaloOaOrderSends PRIMARY KEY,
        UserId varchar(40) NOT NULL,
        SentAt datetime2(3) NOT NULL CONSTRAINT DF_ZaloOaOrderSends_SentAt DEFAULT SYSUTCDATETIME(),
        Result nvarchar(500) NULL
    );
    PRINT N'dbo.ZaloOaOrderSends created';
END ELSE PRINT N'dbo.ZaloOaOrderSends exists';
COMMIT;
PRINT N'083-zalo-oa-chat.sql: OK';
