-- WEBSITE-TA - Website media: MP4 videos up to 200 MB (operator 2026-11-30: "Tăng giới hạn lên 200MB rồi upload lên", for the
-- TVC "Hóa đơn 24/7", 104 MB). CK_WMd_Size: MP4 26214400 → 209715200 bytes; images 5 MB, PDF 10 MB and YouTube rows unchanged.
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 066.
-- Only widens a CHECK constraint; no row is changed (every stored row still passes). Idempotent.
-- Verify: database/scripts/135-verify-website-video-200mb.sql. Rollback: database/scripts/136-rollback-website-video-200mb.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_WMd_Size' AND parent_object_id = OBJECT_ID(N'dbo.WebsiteMedia')
               AND definition LIKE N'%ExternalUrl%')
 THROW 51001, 'Precondition failed: CK_WMd_Size of migration 066 missing', 1;
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_WMd_Size' AND parent_object_id = OBJECT_ID(N'dbo.WebsiteMedia')
               AND definition LIKE N'%209715200%')
BEGIN
    ALTER TABLE dbo.WebsiteMedia DROP CONSTRAINT CK_WMd_Size;
    EXEC (N'ALTER TABLE dbo.WebsiteMedia WITH CHECK ADD CONSTRAINT CK_WMd_Size CHECK (
        (ContentType = ''video/youtube'' AND ByteSize = 0 AND DATALENGTH(Data) = 0 AND ExternalUrl IS NOT NULL)
        OR (ContentType <> ''video/youtube'' AND ByteSize = DATALENGTH(Data) AND ByteSize >= 1 AND ByteSize <=
            CASE ContentType WHEN ''video/mp4'' THEN 209715200 WHEN ''application/pdf'' THEN 10485760 ELSE 5242880 END));');
    PRINT N'CK_WMd_Size: image 5 MB, PDF 10 MB, MP4 200 MB, YouTube link without bytes';
END
COMMIT TRANSACTION;
PRINT N'074-website-video-200mb: done';
