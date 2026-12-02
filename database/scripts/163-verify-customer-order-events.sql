-- CUSTOMER-PORTAL-FOUNDATION - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/088-customer-order-events.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
PRINT N'=== CUSTOMER ORDER EVENTS VERIFY ===';
IF OBJECT_ID(N'dbo.CustomerOrderEvents', N'U') IS NULL
BEGIN
    PRINT N'INFO: dbo.CustomerOrderEvents does not exist';
    PRINT N'VERIFY_STATUS=NOT_APPLIED';
    RETURN;
END
DECLARE @fail int = 0;
IF COL_LENGTH(N'dbo.CustomerOrderEvents', N'Kind') IS NOT NULL PRINT N'PASS: Kind'; ELSE BEGIN PRINT N'FAIL: Kind'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.CustomerOrderEvents', N'Content') = 8000 PRINT N'PASS: Content nvarchar(4000)'; ELSE BEGIN PRINT N'FAIL: Content'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.CustomerOrderEvents', N'ActorUserId') IS NOT NULL PRINT N'PASS: ActorUserId'; ELSE BEGIN PRINT N'FAIL: ActorUserId'; SET @fail += 1; END
IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.CustomerOrderEvents') AND name = N'IX_CustomerOrderEvents_Order')
    PRINT N'PASS: IX_CustomerOrderEvents_Order'; ELSE BEGIN PRINT N'FAIL: IX_CustomerOrderEvents_Order missing'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
