-- CUSTOMER-PORTAL-FOUNDATION - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/100-package-sale-requests.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
IF OBJECT_ID(N'dbo.PackageSaleRequests', N'U') IS NULL
BEGIN PRINT N'VERIFY_STATUS=NOT_APPLIED'; RETURN; END
DECLARE @fail int = 0;
IF COL_LENGTH(N'dbo.PackageSaleRequests', N'Username') IS NOT NULL PRINT N'PASS: PackageSaleRequests.Username'; ELSE BEGIN PRINT N'FAIL: PackageSaleRequests.Username'; SET @fail += 1; END
IF OBJECT_ID(N'FK_PSR_Order', N'F') IS NOT NULL PRINT N'PASS: FK_PSR_Order'; ELSE BEGIN PRINT N'FAIL: FK_PSR_Order'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
