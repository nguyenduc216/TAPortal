-- SERVICE-PACKAGES - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/094-service-sync-and-overage-bills.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
PRINT N'=== SERVICE SYNC AND OVERAGE BILLS VERIFY ===';
IF COL_LENGTH(N'dbo.TingeeWebhookInbox', N'HeldCustomerId') IS NULL AND OBJECT_ID(N'dbo.ServiceOverageBills', N'U') IS NULL
BEGIN
    PRINT N'INFO: dbo.TingeeWebhookInbox.HeldCustomerId and dbo.ServiceOverageBills do not exist';
    PRINT N'VERIFY_STATUS=NOT_APPLIED';
    RETURN;
END
DECLARE @fail int = 0;
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(N'dbo.TingeeWebhookInbox') AND name = N'CK_TWI_Status' AND definition LIKE N'%HELD%') PRINT N'PASS: CK_TWI_Status has HELD'; ELSE BEGIN PRINT N'FAIL: CK_TWI_Status has HELD'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.TingeeWebhookInbox', N'HeldCustomerId') IS NOT NULL PRINT N'PASS: TingeeWebhookInbox.HeldCustomerId'; ELSE BEGIN PRINT N'FAIL: TingeeWebhookInbox.HeldCustomerId'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.TingeeWebhookInbox', N'HeldAt') IS NOT NULL PRINT N'PASS: TingeeWebhookInbox.HeldAt'; ELSE BEGIN PRINT N'FAIL: TingeeWebhookInbox.HeldAt'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.TingeeWebhookInbox', N'NoAutoInvoice') IS NOT NULL PRINT N'PASS: TingeeWebhookInbox.NoAutoInvoice'; ELSE BEGIN PRINT N'FAIL: TingeeWebhookInbox.NoAutoInvoice'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.ServiceOverageBills', N'U') IS NOT NULL PRINT N'PASS: dbo.ServiceOverageBills'; ELSE BEGIN PRINT N'FAIL: dbo.ServiceOverageBills'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.UQ_SOB_Period', N'UQ') IS NOT NULL PRINT N'PASS: UQ_SOB_Period'; ELSE BEGIN PRINT N'FAIL: UQ_SOB_Period'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.UQ_SOB_BillNo', N'UQ') IS NOT NULL PRINT N'PASS: UQ_SOB_BillNo'; ELSE BEGIN PRINT N'FAIL: UQ_SOB_BillNo'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.ServiceUsageEntries', N'BillId') IS NOT NULL PRINT N'PASS: ServiceUsageEntries.BillId'; ELSE BEGIN PRINT N'FAIL: ServiceUsageEntries.BillId'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
