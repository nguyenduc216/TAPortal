-- CUSTOMER-PORTAL-FOUNDATION - ROLLBACK of migrations/076-web-push.sql.
-- Drops dbo.CustomerPushSubscriptions and dbo.CustomerPushPreferences (account switches are lost): devices stop receiving notifications from Hóa đơn tự động (users turn them on again
-- after the migration is re-run). dbo.WebPushKeys (059, shared with T.A Portal) is not touched.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.CustomerPushSubscriptions', N'U') IS NOT NULL DROP TABLE dbo.CustomerPushSubscriptions;
IF OBJECT_ID(N'dbo.CustomerPushPreferences', N'U') IS NOT NULL DROP TABLE dbo.CustomerPushPreferences;
COMMIT;
PRINT N'140-rollback-web-push.sql: OK';
