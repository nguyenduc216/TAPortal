-- WEBSITE-TA - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/075-website-post-video-options.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
DECLARE @f bit = CASE WHEN COL_LENGTH(N'dbo.WebsitePosts', N'VideoFullscreen') IS NULL THEN 0 ELSE 1 END,
        @s bit = CASE WHEN COL_LENGTH(N'dbo.WebsitePosts', N'VideoSound') IS NULL THEN 0 ELSE 1 END;
IF @f = 0 AND @s = 0
BEGIN PRINT N'INFO: neither column exists'; PRINT N'VERIFY_STATUS=NOT_APPLIED'; RETURN; END
DECLARE @fail int = 0;
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.WebsitePosts') AND name = N'VideoFullscreen' AND is_nullable = 1 AND system_type_id = 104)
    PRINT N'PASS: WebsitePosts.VideoFullscreen bit NULL'; ELSE BEGIN PRINT N'FAIL: VideoFullscreen missing or wrong'; SET @fail += 1; END
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.WebsitePosts') AND name = N'VideoSound' AND is_nullable = 1 AND system_type_id = 104)
    PRINT N'PASS: WebsitePosts.VideoSound bit NULL'; ELSE BEGIN PRINT N'FAIL: VideoSound missing or wrong'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
