-- SERVICE-PACKAGES - ROLLBACK of migrations/097-service-accounts-and-staff.sql.
-- Turns STAFF members into VIEWER (the old read-only role), restores CK_CPM_Role, drops Department, Position,
-- dbo.Customers.ServiceAccountId and its index (workspaces become separate accounts again).
-- The applications read these columns: deploy the previous build before running this outside the dry-run.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
UPDATE dbo.CustomerPortalMemberships SET PortalRole = 'VIEWER' WHERE PortalRole = 'STAFF';
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(N'dbo.CustomerPortalMemberships') AND name = N'CK_CPM_Role' AND definition LIKE N'%STAFF%')
BEGIN
 ALTER TABLE dbo.CustomerPortalMemberships DROP CONSTRAINT CK_CPM_Role;
 ALTER TABLE dbo.CustomerPortalMemberships WITH CHECK ADD CONSTRAINT CK_CPM_Role CHECK (PortalRole IN ('OWNER','ADMIN','VIEWER'));
END
IF COL_LENGTH(N'dbo.CustomerPortalMemberships', N'Department') IS NOT NULL ALTER TABLE dbo.CustomerPortalMemberships DROP COLUMN Department;
IF COL_LENGTH(N'dbo.CustomerPortalMemberships', N'Position') IS NOT NULL ALTER TABLE dbo.CustomerPortalMemberships DROP COLUMN Position;
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Customers_ServiceAccount' AND object_id = OBJECT_ID(N'dbo.Customers')) DROP INDEX IX_Customers_ServiceAccount ON dbo.Customers;
IF OBJECT_ID(N'dbo.FK_Customers_ServiceAccount', N'F') IS NOT NULL ALTER TABLE dbo.Customers DROP CONSTRAINT FK_Customers_ServiceAccount;
IF COL_LENGTH(N'dbo.Customers', N'ServiceAccountId') IS NOT NULL ALTER TABLE dbo.Customers DROP COLUMN ServiceAccountId;
COMMIT;
PRINT N'180-rollback-service-accounts-and-staff.sql: OK';
