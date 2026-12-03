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
IF OBJECT_ID(N'dbo.CK_PRT_Kind', N'C') IS NOT NULL PRINT N'PASS: CK_PRT_Kind'; ELSE BEGIN PRINT N'FAIL: CK_PRT_Kind'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.CK_PRT_Status', N'C') IS NOT NULL PRINT N'PASS: CK_PRT_Status'; ELSE BEGIN PRINT N'FAIL: CK_PRT_Status'; SET @fail += 1; END
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_PRT_Customer' AND object_id = OBJECT_ID(N'dbo.PaymentRequestTemplates')) PRINT N'PASS: IX_PRT_Customer'; ELSE BEGIN PRINT N'FAIL: IX_PRT_Customer'; SET @fail += 1; END
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_PRT_Default' AND is_unique = 1 AND has_filter = 1 AND object_id = OBJECT_ID(N'dbo.PaymentRequestTemplates')) PRINT N'PASS: UX_PRT_Default'; ELSE BEGIN PRINT N'FAIL: UX_PRT_Default'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
