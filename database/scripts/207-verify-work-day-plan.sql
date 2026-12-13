-- CONTRACTS-AND-TASKS lịch hẹn / kế hoạch ngày - READ ONLY; SQL Server 2014; output only Messages.
-- Run after migrations/111-work-day-plan.sql. Expected last line: VERIFY_STATUS=PASS (NOT_APPLIED before the migration).
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
    THROW 51000, 'FAIL: Expected database TAPortalSys', 1;
IF COL_LENGTH(N'dbo.WorkTasks', N'StartTime') IS NULL AND OBJECT_ID(N'dbo.WorkTaskWatchers', N'U') IS NULL AND OBJECT_ID(N'dbo.WorkTaskReminders', N'U') IS NULL
BEGIN PRINT N'VERIFY_STATUS=NOT_APPLIED'; RETURN; END
DECLARE @fail int = 0;
DECLARE @c TABLE (Name sysname PRIMARY KEY);
INSERT @c VALUES (N'StartTime'),(N'EndTime'),(N'ContactName'),(N'ContactPhone'),(N'Location'),(N'MapUrl'),(N'RemindDays'),(N'RemindMinutes');
DECLARE @n sysname;
DECLARE c CURSOR LOCAL FAST_FORWARD FOR SELECT Name FROM @c;
OPEN c; FETCH NEXT FROM c INTO @n;
WHILE @@FETCH_STATUS = 0
BEGIN
    IF COL_LENGTH(N'dbo.WorkTasks', @n) IS NOT NULL PRINT N'PASS: WorkTasks.' + @n;
    ELSE BEGIN PRINT N'FAIL: WorkTasks.' + @n; SET @fail += 1; END
    FETCH NEXT FROM c INTO @n;
END
CLOSE c; DEALLOCATE c;
IF OBJECT_ID(N'dbo.CK_WorkTasks_PlanTime', N'C') IS NOT NULL AND OBJECT_ID(N'dbo.CK_WorkTasks_RemindDays', N'C') IS NOT NULL AND OBJECT_ID(N'dbo.CK_WorkTasks_RemindMinutes', N'C') IS NOT NULL
    PRINT N'PASS: WorkTasks plan checks'; ELSE BEGIN PRINT N'FAIL: WorkTasks plan checks'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.WorkTaskWatchers', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.WorkTaskWatchers', N'CanEdit') IS NOT NULL AND COL_LENGTH(N'dbo.WorkTaskWatchers', N'Notify') IS NOT NULL
    PRINT N'PASS: dbo.WorkTaskWatchers'; ELSE BEGIN PRINT N'FAIL: dbo.WorkTaskWatchers'; SET @fail += 1; END
IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.WorkTaskWatchers') AND name = N'IX_WorkTaskWatchers_Employee')
    PRINT N'PASS: IX_WorkTaskWatchers_Employee'; ELSE BEGIN PRINT N'FAIL: IX_WorkTaskWatchers_Employee'; SET @fail += 1; END
IF OBJECT_ID(N'dbo.WorkTaskReminders', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.PK_WorkTaskReminders', N'PK') IS NOT NULL
    PRINT N'PASS: dbo.WorkTaskReminders'; ELSE BEGIN PRINT N'FAIL: dbo.WorkTaskReminders'; SET @fail += 1; END
PRINT N'VERIFY_STATUS=' + CASE WHEN @fail = 0 THEN N'PASS' ELSE N'FAIL' END;
