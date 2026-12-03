-- SERVICE-PACKAGES - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/097-service-accounts-and-staff.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
PRINT N'=== SERVICE ACCOUNTS AND STAFF VERIFY ===';
IF COL_LENGTH(N'dbo.Customers', N'ServiceAccountId') IS NULL AND COL_LENGTH(N'dbo.CustomerPortalMemberships', N'Department') IS NULL
BEGIN
    PRINT N'INFO: dbo.Customers.ServiceAccountId and membership Department do not exist';
    PRINT N'VERIFY_STATUS=NOT_APPLIED';
    RETURN;
END
DECLARE @fail int = 0;
IF COL_LENGTH(N'dbo.Customers', N'ServiceAccountId') IS NOT NULL PRINT N'PASS: Customers.ServiceAccountId'; ELSE BEGIN PRINT N'FAIL: Customers.ServiceAccountId'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.FK_Customers_ServiceAccount', N'F') IS NOT NULL PRINT N'PASS: FK_Customers_ServiceAccount'; ELSE BEGIN PRINT N'FAIL: FK_Customers_ServiceAccount'; SET @fail += 1; END
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Customers_ServiceAccount' AND object_id = OBJECT_ID(N'dbo.Customers')) PRINT N'PASS: IX_Customers_ServiceAccount'; ELSE BEGIN PRINT N'FAIL: IX_Customers_ServiceAccount'; SET @fail += 1; END
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(N'dbo.CustomerPortalMemberships') AND name = N'CK_CPM_Role' AND definition LIKE N'%STAFF%') PRINT N'PASS: CK_CPM_Role has STAFF'; ELSE BEGIN PRINT N'FAIL: CK_CPM_Role has STAFF'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.CustomerPortalMemberships', N'Department') IS NOT NULL PRINT N'PASS: CustomerPortalMemberships.Department'; ELSE BEGIN PRINT N'FAIL: CustomerPortalMemberships.Department'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.CustomerPortalMemberships', N'Position') IS NOT NULL PRINT N'PASS: CustomerPortalMemberships.Position'; ELSE BEGIN PRINT N'FAIL: CustomerPortalMemberships.Position'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
