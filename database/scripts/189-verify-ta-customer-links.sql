-- CUSTOMER-PORTAL-FOUNDATION - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/102-ta-customer-links.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
IF COL_LENGTH(N'dbo.CustomerBuyers', N'LinkedCustomerId') IS NULL
BEGIN PRINT N'VERIFY_STATUS=NOT_APPLIED'; RETURN; END
DECLARE @fail int = 0;
IF OBJECT_ID(N'FK_CB_LinkedCustomer', N'F') IS NOT NULL PRINT N'PASS: FK_CB_LinkedCustomer'; ELSE BEGIN PRINT N'FAIL: FK_CB_LinkedCustomer'; SET @fail += 1; END
IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.CustomerBuyers') AND name = N'UX_CB_Customer_Linked' AND is_unique = 1 AND has_filter = 1)
    PRINT N'PASS: UX_CB_Customer_Linked'; ELSE BEGIN PRINT N'FAIL: UX_CB_Customer_Linked'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
