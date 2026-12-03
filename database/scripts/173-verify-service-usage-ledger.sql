-- SERVICE-PACKAGES - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/093-service-usage-ledger.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
PRINT N'=== SERVICE USAGE LEDGER VERIFY ===';
IF OBJECT_ID(N'dbo.ServiceUsageEntries', N'U') IS NULL AND OBJECT_ID(N'dbo.ServiceUsageAlerts', N'U') IS NULL AND OBJECT_ID(N'dbo.ServiceUsageState', N'U') IS NULL
BEGIN
    PRINT N'INFO: service usage tables do not exist';
    PRINT N'VERIFY_STATUS=NOT_APPLIED';
    RETURN;
END
DECLARE @fail int = 0;
IF OBJECT_ID(N'dbo.ServiceUsageEntries', N'U') IS NOT NULL PRINT N'PASS: dbo.ServiceUsageEntries'; ELSE BEGIN PRINT N'FAIL: dbo.ServiceUsageEntries'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.UQ_SUE_Transaction', N'UQ') IS NOT NULL PRINT N'PASS: UQ_SUE_Transaction'; ELSE BEGIN PRINT N'FAIL: UQ_SUE_Transaction'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.CK_SUE_Kind', N'C') IS NOT NULL PRINT N'PASS: CK_SUE_Kind'; ELSE BEGIN PRINT N'FAIL: CK_SUE_Kind'; SET @fail += 1; END
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SUE_Customer' AND object_id = OBJECT_ID(N'dbo.ServiceUsageEntries')) PRINT N'PASS: IX_SUE_Customer'; ELSE BEGIN PRINT N'FAIL: IX_SUE_Customer'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.ServiceUsageAlerts', N'U') IS NOT NULL PRINT N'PASS: dbo.ServiceUsageAlerts'; ELSE BEGIN PRINT N'FAIL: dbo.ServiceUsageAlerts'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.UQ_SUA', N'UQ') IS NOT NULL PRINT N'PASS: UQ_SUA'; ELSE BEGIN PRINT N'FAIL: UQ_SUA'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.ServiceUsageState', N'U') IS NOT NULL PRINT N'PASS: dbo.ServiceUsageState'; ELSE BEGIN PRINT N'FAIL: dbo.ServiceUsageState'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.ServiceUsageState', N'U') IS NOT NULL
BEGIN
    IF EXISTS (SELECT 1 FROM dbo.ServiceUsageState WHERE Id = 1) PRINT N'PASS: ServiceUsageState start row'; ELSE BEGIN PRINT N'FAIL: ServiceUsageState start row'; SET @fail += 1; END
END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
