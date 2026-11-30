-- CUSTOMER-PORTAL-FOUNDATION - Web push (operator 2026-11-30: "tạo thông báo đẩy của hệ thống khi có tiền chuyển về hay là có
-- thông báo mới"). The e-invoice portal installed as an app shows a system notification on each signed-in device that turned it on.
--   The VAPID key pair is T.A Portal's (dbo.WebPushKeys, migration 059): one key pair for both sites.
--   dbo.CustomerPushSubscriptions: one row per (company, user, browser push endpoint). Endpoint is unique per device.
--   dbo.CustomerPushPreferences: the account's switch ("cài đặt theo tài khoản để tắt thông báo đẩy"); no row = on.
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 075 (and 059).
-- New tables only; no existing row is changed. Idempotent.
-- Verify: database/scripts/139-verify-web-push.sql. Rollback: database/scripts/140-rollback-web-push.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.Customers', N'U') IS NULL OR OBJECT_ID(N'dbo.Users', N'U') IS NULL OR OBJECT_ID(N'dbo.CustomerPortalMemberships', N'U') IS NULL
    OR OBJECT_ID(N'dbo.WebPushKeys', N'U') IS NULL
 THROW 51001, 'Precondition failed: dbo.Customers / dbo.Users / dbo.CustomerPortalMemberships / dbo.WebPushKeys (059) missing; no changes executed', 1;
IF OBJECT_ID(N'dbo.CustomerPushSubscriptions', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.CustomerPushSubscriptions
    (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_CustomerPushSubscriptions PRIMARY KEY,
        CustomerId uniqueidentifier NOT NULL CONSTRAINT FK_CPS_Push_Customer REFERENCES dbo.Customers(Id),
        UserId uniqueidentifier NOT NULL CONSTRAINT FK_CPS_Push_User REFERENCES dbo.Users(Id),
        Endpoint nvarchar(800) NOT NULL,
        EndpointHash binary(32) NOT NULL,
        P256dh varchar(120) NOT NULL,
        Auth varchar(40) NOT NULL,
        UserAgent nvarchar(300) NULL,
        FailCount int NOT NULL CONSTRAINT DF_CPS_Push_FailCount DEFAULT 0,
        LastSentAt datetime2(3) NULL,
        CreatedAt datetime2(3) NOT NULL CONSTRAINT DF_CPS_Push_CreatedAt DEFAULT SYSUTCDATETIME(),
        UpdatedAt datetime2(3) NOT NULL CONSTRAINT DF_CPS_Push_UpdatedAt DEFAULT SYSUTCDATETIME()
    );
    CREATE UNIQUE INDEX UX_CPS_Push_Device ON dbo.CustomerPushSubscriptions(CustomerId, UserId, EndpointHash);
    PRINT N'dbo.CustomerPushSubscriptions created';
END ELSE PRINT N'dbo.CustomerPushSubscriptions exists';
IF OBJECT_ID(N'dbo.CustomerPushPreferences', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.CustomerPushPreferences
    (
        UserId uniqueidentifier NOT NULL CONSTRAINT PK_CustomerPushPreferences PRIMARY KEY CONSTRAINT FK_CPP_User REFERENCES dbo.Users(Id),
        PushEnabled bit NOT NULL CONSTRAINT DF_CPP_PushEnabled DEFAULT 1,
        UpdatedAt datetime2(3) NOT NULL CONSTRAINT DF_CPP_UpdatedAt DEFAULT SYSUTCDATETIME()
    );
    PRINT N'dbo.CustomerPushPreferences created';
END ELSE PRINT N'dbo.CustomerPushPreferences exists';
COMMIT;
PRINT N'076-web-push.sql: OK';
