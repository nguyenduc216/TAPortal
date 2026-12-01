-- CUSTOMER-PORTAL-FOUNDATION - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/080-order-manual-payments.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
PRINT N'=== ORDER MANUAL PAYMENTS VERIFY ===';
IF OBJECT_ID(N'dbo.CustomerOrderManualPayments', N'U') IS NULL
BEGIN
    PRINT N'INFO: dbo.CustomerOrderManualPayments does not exist';
    PRINT N'VERIFY_STATUS=NOT_APPLIED';
    RETURN;
END
DECLARE @fail int = 0;
IF COL_LENGTH(N'dbo.CustomerOrderManualPayments', N'OrderId') IS NOT NULL AND COL_LENGTH(N'dbo.CustomerOrderManualPayments', N'Amount') IS NOT NULL
        AND COL_LENGTH(N'dbo.CustomerOrderManualPayments', N'Method') IS NOT NULL AND COL_LENGTH(N'dbo.CustomerOrderManualPayments', N'Note') IS NOT NULL
        AND COL_LENGTH(N'dbo.CustomerOrderManualPayments', N'PaidAt') IS NOT NULL AND COL_LENGTH(N'dbo.CustomerOrderManualPayments', N'CreatedBy') IS NOT NULL
    PRINT N'PASS: columns'; ELSE BEGIN PRINT N'FAIL: columns missing'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.FK_COMP_Customer', N'F') IS NOT NULL AND OBJECT_ID(N'dbo.FK_COMP_Order', N'F') IS NOT NULL
    PRINT N'PASS: foreign keys'; ELSE BEGIN PRINT N'FAIL: foreign keys missing'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.CK_COMP_Amount', N'C') IS NOT NULL AND OBJECT_ID(N'dbo.CK_COMP_Method', N'C') IS NOT NULL
    PRINT N'PASS: checks'; ELSE BEGIN PRINT N'FAIL: checks missing'; SET @fail += 1; END
IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.CustomerOrderManualPayments') AND name = N'IX_COMP_Order')
    PRINT N'PASS: index'; ELSE BEGIN PRINT N'FAIL: IX_COMP_Order missing'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
