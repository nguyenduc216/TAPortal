-- WEBSITE-TA - Per-post video options (operator 2026-11-30: "Thêm cài đặt trong bài video cho phép có/không tự động fullscreen,
-- và có/không tự động mở tiếng khi mở trang").
--   dbo.WebsitePosts.VideoFullscreen bit NULL: open the video full screen on page load; NULL = site setting video.fullscreen.
--   dbo.WebsitePosts.VideoSound bit NULL: play with sound on page load (1) or muted (0); NULL = site setting video.autoplay.
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 074.
-- Adds two nullable columns; no existing row is changed. Idempotent.
-- Verify: database/scripts/137-verify-website-post-video-options.sql. Rollback: database/scripts/138-rollback-website-post-video-options.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.WebsitePosts', N'U') IS NULL
 THROW 51001, 'Precondition failed: dbo.WebsitePosts missing (migration 035); no changes executed', 1;
IF COL_LENGTH(N'dbo.WebsitePosts', N'VideoFullscreen') IS NULL
BEGIN
    ALTER TABLE dbo.WebsitePosts ADD VideoFullscreen bit NULL;
    PRINT N'dbo.WebsitePosts.VideoFullscreen added';
END ELSE PRINT N'dbo.WebsitePosts.VideoFullscreen exists';
IF COL_LENGTH(N'dbo.WebsitePosts', N'VideoSound') IS NULL
BEGIN
    ALTER TABLE dbo.WebsitePosts ADD VideoSound bit NULL;
    PRINT N'dbo.WebsitePosts.VideoSound added';
END ELSE PRINT N'dbo.WebsitePosts.VideoSound exists';
COMMIT;
PRINT N'075-website-post-video-options.sql: OK';
