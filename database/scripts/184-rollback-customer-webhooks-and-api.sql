-- SERVICE-PACKAGES - ROLLBACK of migrations/099-customer-webhooks-and-api.sql.
-- Drops dbo.CustomerWebhookDeliveries, dbo.CustomerWebhooks and dbo.CustomerApiKeys (webhook settings, delivery log and API keys are lost).
-- The applications read these tables: deploy the previous build before running this outside the dry-run.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.CustomerWebhookDeliveries', N'U') IS NOT NULL DROP TABLE dbo.CustomerWebhookDeliveries;
IF OBJECT_ID(N'dbo.CustomerWebhooks', N'U') IS NOT NULL DROP TABLE dbo.CustomerWebhooks;
IF OBJECT_ID(N'dbo.CustomerApiKeys', N'U') IS NOT NULL DROP TABLE dbo.CustomerApiKeys;
COMMIT;
PRINT N'184-rollback-customer-webhooks-and-api.sql: OK';
