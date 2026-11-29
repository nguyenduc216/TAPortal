-- WEBSITE-TA - ROLLBACK of migrations/074-website-video-200mb.sql: CK_WMd_Size back to MP4 ≤ 25 MB (migration 066).
-- Fails (and changes nothing) while a stored MP4 is larger than 25 MB: delete or replace those videos first.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_WMd_Size' AND parent_object_id = OBJECT_ID(N'dbo.WebsiteMedia')
           AND definition LIKE N'%209715200%')
BEGIN
    ALTER TABLE dbo.WebsiteMedia DROP CONSTRAINT CK_WMd_Size;
    EXEC (N'ALTER TABLE dbo.WebsiteMedia WITH CHECK ADD CONSTRAINT CK_WMd_Size CHECK (
        (ContentType = ''video/youtube'' AND ByteSize = 0 AND DATALENGTH(Data) = 0 AND ExternalUrl IS NOT NULL)
        OR (ContentType <> ''video/youtube'' AND ByteSize = DATALENGTH(Data) AND ByteSize >= 1 AND ByteSize <=
            CASE ContentType WHEN ''video/mp4'' THEN 26214400 WHEN ''application/pdf'' THEN 10485760 ELSE 5242880 END));');
END
COMMIT TRANSACTION;
PRINT N'136-rollback-website-video-200mb.sql: OK';
