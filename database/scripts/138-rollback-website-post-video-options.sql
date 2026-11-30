-- WEBSITE-TA - ROLLBACK of migrations/075-website-post-video-options.sql.
-- Drops both columns; video posts then follow the site settings video.fullscreen / video.autoplay again.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF COL_LENGTH(N'dbo.WebsitePosts', N'VideoFullscreen') IS NOT NULL ALTER TABLE dbo.WebsitePosts DROP COLUMN VideoFullscreen;
IF COL_LENGTH(N'dbo.WebsitePosts', N'VideoSound') IS NOT NULL ALTER TABLE dbo.WebsitePosts DROP COLUMN VideoSound;
COMMIT;
PRINT N'138-rollback-website-post-video-options.sql: OK';
