-- CONTRACTS-AND-TASKS - Lịch hẹn và kế hoạch ngày trong "Việc của tôi" (operator 2026-12-14).
-- Change CONTRACTS-AND-TASKS-CHG-20261213T175230Z-59E1FC.
--   dbo.WorkTasks           + StartTime / EndTime (giờ hẹn, on the task's DueDate), ContactName / ContactPhone (gặp ai),
--                             Location / MapUrl (địa điểm, link Google Maps), RemindDays (nhắc trước N ngày, 0 = sáng cùng
--                             ngày), RemindMinutes (nhắc trước giờ hẹn N phút). All NULL: existing tasks are unchanged.
--   dbo.WorkTaskWatchers    người theo dõi: see the task and its plan; CanEdit = may edit it; Notify = receives push
--                             notifications of its changes and reminders.
--   dbo.WorkTaskReminders   one row per reminder already sent (task, kind, date|time|lead), so a reminder goes out once
--                             and again only when the date, time or lead changes.
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 110.
-- Adds nullable columns and two new tables; no existing row changes. Idempotent.
-- Verify: database/scripts/207-verify-work-day-plan.sql. Rollback: database/scripts/208-rollback-work-day-plan.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
-- Equivalent required positive guard: DB_NAME() = 'TAPortalSys'. No USE statement.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.WorkTasks', N'U') IS NULL OR OBJECT_ID(N'dbo.Employees', N'U') IS NULL
 THROW 51001, 'Precondition failed: dbo.WorkTasks or dbo.Employees missing; no changes executed', 1;

IF COL_LENGTH(N'dbo.WorkTasks', N'StartTime') IS NULL
BEGIN
    ALTER TABLE dbo.WorkTasks ADD
        StartTime time(0) NULL,
        EndTime time(0) NULL,
        ContactName nvarchar(200) NULL,
        ContactPhone varchar(30) NULL,
        Location nvarchar(300) NULL,
        MapUrl nvarchar(500) NULL,
        RemindDays tinyint NULL,
        RemindMinutes smallint NULL,
        CONSTRAINT CK_WorkTasks_PlanTime CHECK (EndTime IS NULL OR (StartTime IS NOT NULL AND EndTime > StartTime)),
        CONSTRAINT CK_WorkTasks_RemindDays CHECK (RemindDays IS NULL OR RemindDays BETWEEN 0 AND 60),
        CONSTRAINT CK_WorkTasks_RemindMinutes CHECK (RemindMinutes IS NULL OR RemindMinutes BETWEEN 1 AND 1440);
    PRINT N'dbo.WorkTasks plan columns added';
END ELSE PRINT N'dbo.WorkTasks plan columns exist';

IF OBJECT_ID(N'dbo.WorkTaskWatchers', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.WorkTaskWatchers (
        TaskId uniqueidentifier NOT NULL,
        EmployeeId uniqueidentifier NOT NULL,
        CanEdit bit NOT NULL CONSTRAINT DF_WorkTaskWatchers_CanEdit DEFAULT 0,
        Notify bit NOT NULL CONSTRAINT DF_WorkTaskWatchers_Notify DEFAULT 1,
        IsActive bit NOT NULL CONSTRAINT DF_WorkTaskWatchers_IsActive DEFAULT 1,
        CreatedAt datetime2(3) NOT NULL CONSTRAINT DF_WorkTaskWatchers_CreatedAt DEFAULT SYSUTCDATETIME(),
        CreatedBy uniqueidentifier NULL,
        UpdatedAt datetime2(3) NULL,
        UpdatedBy uniqueidentifier NULL,
        CONSTRAINT PK_WorkTaskWatchers PRIMARY KEY (TaskId, EmployeeId),
        CONSTRAINT FK_WorkTaskWatchers_Task FOREIGN KEY (TaskId) REFERENCES dbo.WorkTasks(Id),
        CONSTRAINT FK_WorkTaskWatchers_Employee FOREIGN KEY (EmployeeId) REFERENCES dbo.Employees(Id)
    );
    CREATE INDEX IX_WorkTaskWatchers_Employee ON dbo.WorkTaskWatchers(EmployeeId, IsActive) INCLUDE (TaskId, CanEdit, Notify);
    PRINT N'dbo.WorkTaskWatchers created';
END ELSE PRINT N'dbo.WorkTaskWatchers exists';

IF OBJECT_ID(N'dbo.WorkTaskReminders', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.WorkTaskReminders (
        TaskId uniqueidentifier NOT NULL,
        Kind varchar(10) NOT NULL,
        DueKey varchar(40) NOT NULL,
        SentAt datetime2(3) NOT NULL CONSTRAINT DF_WorkTaskReminders_SentAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT PK_WorkTaskReminders PRIMARY KEY (TaskId, Kind, DueKey),
        CONSTRAINT FK_WorkTaskReminders_Task FOREIGN KEY (TaskId) REFERENCES dbo.WorkTasks(Id),
        CONSTRAINT CK_WorkTaskReminders_Kind CHECK (Kind IN ('DAYS','MINUTES'))
    );
    PRINT N'dbo.WorkTaskReminders created';
END ELSE PRINT N'dbo.WorkTaskReminders exists';

COMMIT;
PRINT N'111-work-day-plan.sql: OK';
