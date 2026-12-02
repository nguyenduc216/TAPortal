-- CUSTOMER-PORTAL-FOUNDATION - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/085-user-tour-reads.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
PRINT N'=== CUSTOMER TOUR READS VERIFY ===';
IF OBJECT_ID(N'dbo.CustomerTourReads', N'U') IS NULL
BEGIN
    PRINT N'INFO: dbo.CustomerTourReads does not exist';
    PRINT N'VERIFY_STATUS=NOT_APPLIED';
    RETURN;
END
DECLARE @fail int = 0;
IF COL_LENGTH(N'dbo.CustomerTourReads', N'TourId') = 40 PRINT N'PASS: TourId varchar(40)'; ELSE BEGIN PRINT N'FAIL: TourId column'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.CustomerTourReads', N'ReadAt') IS NOT NULL PRINT N'PASS: ReadAt'; ELSE BEGIN PRINT N'FAIL: ReadAt column'; SET @fail += 1; END
IF EXISTS (SELECT 1 FROM sys.key_constraints WHERE parent_object_id = OBJECT_ID(N'dbo.CustomerTourReads') AND name = N'PK_CustomerTourReads')
    PRINT N'PASS: PK_CustomerTourReads'; ELSE BEGIN PRINT N'FAIL: PK_CustomerTourReads missing'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
