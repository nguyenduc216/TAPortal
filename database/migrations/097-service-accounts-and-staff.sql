-- SERVICE-PACKAGES phase 5 (operator 2026-12-03: "Đúng, dùng chung"): a service account groups the workspaces of one owner.
-- dbo.Customers.ServiceAccountId points a workspace at the account's first workspace (NULL = the workspace is itself the
-- account): packages are bought by the account and every workspace takes transactions from them. Members get a department
-- and a position, and the role STAFF ("Nhân viên": creates orders and sends QR codes, sees every order of its workspace).
-- Change SERVICE-PACKAGES-CHG-20261203T000013Z-19B013 (phase 5 follow-up).
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 096.
-- Widens CK_CPM_Role (adds STAFF), adds nullable columns; no existing row changes. Idempotent.
-- Verify: database/scripts/179-verify-service-accounts-and-staff.sql. Rollback: database/scripts/180-rollback-service-accounts-and-staff.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
-- Equivalent required positive guard: DB_NAME() = 'TAPortalSys'. No USE statement.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.CustomerPortalMemberships', N'U') IS NULL OR OBJECT_ID(N'dbo.ServiceOverageBills', N'U') IS NULL
 THROW 51001, 'Precondition failed: migrations 008/096 missing; no changes executed', 1;

IF COL_LENGTH(N'dbo.Customers', N'ServiceAccountId') IS NULL
BEGIN
 ALTER TABLE dbo.Customers ADD ServiceAccountId uniqueidentifier NULL CONSTRAINT FK_Customers_ServiceAccount REFERENCES dbo.Customers(Id);
 PRINT N'dbo.Customers.ServiceAccountId added';
END ELSE PRINT N'dbo.Customers.ServiceAccountId exists';
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Customers_ServiceAccount' AND object_id = OBJECT_ID(N'dbo.Customers'))
 EXEC(N'CREATE INDEX IX_Customers_ServiceAccount ON dbo.Customers(ServiceAccountId) WHERE ServiceAccountId IS NOT NULL;');

IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(N'dbo.CustomerPortalMemberships') AND name = N'CK_CPM_Role' AND definition LIKE N'%STAFF%')
BEGIN
 IF OBJECT_ID(N'dbo.CK_CPM_Role', N'C') IS NOT NULL ALTER TABLE dbo.CustomerPortalMemberships DROP CONSTRAINT CK_CPM_Role;
 ALTER TABLE dbo.CustomerPortalMemberships WITH CHECK ADD CONSTRAINT CK_CPM_Role CHECK (PortalRole IN ('OWNER','ADMIN','VIEWER','STAFF'));
 PRINT N'CK_CPM_Role widened (STAFF)';
END ELSE PRINT N'CK_CPM_Role already has STAFF';
IF COL_LENGTH(N'dbo.CustomerPortalMemberships', N'Department') IS NULL BEGIN ALTER TABLE dbo.CustomerPortalMemberships ADD Department nvarchar(100) NULL; PRINT N'Department added'; END ELSE PRINT N'Department exists';
IF COL_LENGTH(N'dbo.CustomerPortalMemberships', N'Position') IS NULL BEGIN ALTER TABLE dbo.CustomerPortalMemberships ADD Position nvarchar(100) NULL; PRINT N'Position added'; END ELSE PRINT N'Position exists';
COMMIT;
PRINT N'097-service-accounts-and-staff.sql: OK';
