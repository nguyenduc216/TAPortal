-- ZALO-MINI-APP - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/106-buyer-extra-zalo.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
IF COL_LENGTH(N'dbo.CustomerBuyers', N'ZaloPaymentPhones') IS NULL AND COL_LENGTH(N'dbo.CustomerBuyers', N'ZaloInvoicePhones') IS NULL
BEGIN PRINT N'VERIFY_STATUS=NOT_APPLIED'; RETURN; END
DECLARE @fail int = 0;
IF COL_LENGTH(N'dbo.CustomerBuyers', N'ZaloPaymentPhones') IS NOT NULL PRINT N'PASS: CustomerBuyers.ZaloPaymentPhones'; ELSE BEGIN PRINT N'FAIL: CustomerBuyers.ZaloPaymentPhones'; SET @fail += 1; END
IF COL_LENGTH(N'dbo.CustomerBuyers', N'ZaloInvoicePhones') IS NOT NULL PRINT N'PASS: CustomerBuyers.ZaloInvoicePhones'; ELSE BEGIN PRINT N'FAIL: CustomerBuyers.ZaloInvoicePhones'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
