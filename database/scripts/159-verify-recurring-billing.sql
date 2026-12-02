-- CUSTOMER-PORTAL-FOUNDATION - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/086-recurring-billing.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
PRINT N'=== RECURRING BILLING VERIFY ===';
IF OBJECT_ID(N'dbo.CustomerRecurringPlans', N'U') IS NULL AND OBJECT_ID(N'dbo.CustomerRecurringRuns', N'U') IS NULL
BEGIN
    PRINT N'INFO: dbo.CustomerRecurringPlans and dbo.CustomerRecurringRuns do not exist';
    PRINT N'VERIFY_STATUS=NOT_APPLIED';
    RETURN;
END
DECLARE @fail int = 0;
IF OBJECT_ID(N'dbo.CustomerRecurringPlans', N'U') IS NOT NULL PRINT N'PASS: dbo.CustomerRecurringPlans'; ELSE BEGIN PRINT N'FAIL: dbo.CustomerRecurringPlans missing'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.CustomerRecurringRuns', N'U') IS NOT NULL PRINT N'PASS: dbo.CustomerRecurringRuns'; ELSE BEGIN PRINT N'FAIL: dbo.CustomerRecurringRuns missing'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.CustomerRecurringPlans', N'Content') = 400 PRINT N'PASS: Plans.Content nvarchar(200)'; ELSE BEGIN PRINT N'FAIL: Plans.Content'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.CustomerRecurringPlans', N'SendDay') IS NOT NULL PRINT N'PASS: Plans.SendDay'; ELSE BEGIN PRINT N'FAIL: Plans.SendDay'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.CustomerRecurringRuns', N'BillDespiteDebt') IS NOT NULL PRINT N'PASS: Runs.BillDespiteDebt'; ELSE BEGIN PRINT N'FAIL: Runs.BillDespiteDebt'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.CustomerRecurringRuns', N'SendStatus') IS NOT NULL PRINT N'PASS: Runs.SendStatus'; ELSE BEGIN PRINT N'FAIL: Runs.SendStatus'; SET @fail += 1; END
IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.CustomerRecurringRuns') AND name = N'UX_RecRun_Plan_Period' AND is_unique = 1)
    PRINT N'PASS: UX_RecRun_Plan_Period'; ELSE BEGIN PRINT N'FAIL: UX_RecRun_Plan_Period missing'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
