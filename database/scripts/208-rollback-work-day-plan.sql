-- CONTRACTS-AND-TASKS lịch hẹn / kế hoạch ngày - ROLLBACK of migrations/111-work-day-plan.sql.
-- Drops dbo.WorkTaskReminders, dbo.WorkTaskWatchers and the plan columns of dbo.WorkTasks (times, contact, place,
-- reminders and watchers entered on tasks are lost). Deploy the previous portal first: the current one uses them.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.WorkTaskReminders', N'U') IS NOT NULL DROP TABLE dbo.WorkTaskReminders;
IF OBJECT_ID(N'dbo.WorkTaskWatchers', N'U') IS NOT NULL DROP TABLE dbo.WorkTaskWatchers;
IF OBJECT_ID(N'dbo.CK_WorkTasks_PlanTime', N'C') IS NOT NULL ALTER TABLE dbo.WorkTasks DROP CONSTRAINT CK_WorkTasks_PlanTime;
IF OBJECT_ID(N'dbo.CK_WorkTasks_RemindDays', N'C') IS NOT NULL ALTER TABLE dbo.WorkTasks DROP CONSTRAINT CK_WorkTasks_RemindDays;
IF OBJECT_ID(N'dbo.CK_WorkTasks_RemindMinutes', N'C') IS NOT NULL ALTER TABLE dbo.WorkTasks DROP CONSTRAINT CK_WorkTasks_RemindMinutes;
IF COL_LENGTH(N'dbo.WorkTasks', N'StartTime') IS NOT NULL ALTER TABLE dbo.WorkTasks DROP COLUMN StartTime;
IF COL_LENGTH(N'dbo.WorkTasks', N'EndTime') IS NOT NULL ALTER TABLE dbo.WorkTasks DROP COLUMN EndTime;
IF COL_LENGTH(N'dbo.WorkTasks', N'ContactName') IS NOT NULL ALTER TABLE dbo.WorkTasks DROP COLUMN ContactName;
IF COL_LENGTH(N'dbo.WorkTasks', N'ContactPhone') IS NOT NULL ALTER TABLE dbo.WorkTasks DROP COLUMN ContactPhone;
IF COL_LENGTH(N'dbo.WorkTasks', N'Location') IS NOT NULL ALTER TABLE dbo.WorkTasks DROP COLUMN Location;
IF COL_LENGTH(N'dbo.WorkTasks', N'MapUrl') IS NOT NULL ALTER TABLE dbo.WorkTasks DROP COLUMN MapUrl;
IF COL_LENGTH(N'dbo.WorkTasks', N'RemindDays') IS NOT NULL ALTER TABLE dbo.WorkTasks DROP COLUMN RemindDays;
IF COL_LENGTH(N'dbo.WorkTasks', N'RemindMinutes') IS NOT NULL ALTER TABLE dbo.WorkTasks DROP COLUMN RemindMinutes;
COMMIT;
PRINT N'208-rollback-work-day-plan.sql: OK';
