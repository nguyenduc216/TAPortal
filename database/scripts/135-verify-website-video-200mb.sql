-- WEBSITE-TA - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/074-website-video-200mb.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
DECLARE @new bit = CASE WHEN EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_WMd_Size' AND parent_object_id = OBJECT_ID(N'dbo.WebsiteMedia')
    AND definition LIKE N'%209715200%') THEN 1 ELSE 0 END;
IF @new = 0
BEGIN PRINT N'INFO: MP4 limit is not 200 MB'; PRINT N'VERIFY_STATUS=NOT_APPLIED'; RETURN; END
DECLARE @ok bit = 1;
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_WMd_Size' AND parent_object_id = OBJECT_ID(N'dbo.WebsiteMedia')
    AND definition LIKE N'%ExternalUrl%' AND definition LIKE N'%10485760%' AND definition LIKE N'%5242880%' AND definition NOT LIKE N'%26214400%')
    PRINT N'PASS: CK_WMd_Size image 5 MB, PDF 10 MB, MP4 200 MB, YouTube without bytes';
ELSE BEGIN PRINT N'FAIL: CK_WMd_Size definition'; SET @ok = 0; END
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(N'dbo.WebsiteMedia') AND name = N'CK_WMd_Size' AND is_not_trusted = 1)
BEGIN PRINT N'FAIL: CK_WMd_Size not trusted'; SET @ok = 0; END
ELSE PRINT N'PASS: CK_WMd_Size trusted';
PRINT N'VERIFY_STATUS=' + CASE WHEN @ok = 1 THEN N'PASS' ELSE N'FAIL' END;
