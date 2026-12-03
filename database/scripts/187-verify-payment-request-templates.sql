-- SERVICE-PACKAGES - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/101-payment-request-templates.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
PRINT N'=== PAYMENT REQUEST TEMPLATES VERIFY ===';
IF OBJECT_ID(N'dbo.PaymentRequestTemplates', N'U') IS NULL
BEGIN
    PRINT N'INFO: dbo.PaymentRequestTemplates does not exist';
    PRINT N'VERIFY_STATUS=NOT_APPLIED';
    RETURN;
END
DECLARE @fail int = 0;
PRINT N'PASS: dbo.PaymentRequestTemplates';
IF OBJECT_ID(N'dbo.CK_PRQT_Kind', N'C') IS NOT NULL PRINT N'PASS: CK_PRQT_Kind'; ELSE BEGIN PRINT N'FAIL: CK_PRQT_Kind'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.CK_PRQT_Status', N'C') IS NOT NULL PRINT N'PASS: CK_PRQT_Status'; ELSE BEGIN PRINT N'FAIL: CK_PRQT_Status'; SET @fail += 1; END
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_PRQT_Customer' AND object_id = OBJECT_ID(N'dbo.PaymentRequestTemplates')) PRINT N'PASS: IX_PRQT_Customer'; ELSE BEGIN PRINT N'FAIL: IX_PRQT_Customer'; SET @fail += 1; END
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_PRQT_Default' AND is_unique = 1 AND has_filter = 1 AND object_id = OBJECT_ID(N'dbo.PaymentRequestTemplates')) PRINT N'PASS: UX_PRQT_Default'; ELSE BEGIN PRINT N'FAIL: UX_PRQT_Default'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
