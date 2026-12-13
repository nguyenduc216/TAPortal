extern alias admin;

using S = admin::TAPortal.Web.Services;

namespace TACustomerPortal.Tests;

// Lịch hẹn và kế hoạch ngày (operator 2026-12-14, migration 111): appointment fields, watchers, reminders.
public sealed class SafeWorkDayPlanTests
{
    private static S.WorkTaskInput Input(Action<S.WorkTaskInput> set)
    {
        var i = new S.WorkTaskInput { Title = "Gặp khách", DueDate = new DateTime(2026, 12, 16) };
        set(i);
        return i;
    }

    [Fact]
    public void AppointmentFieldsAreCleanedAndChecked()
    {
        var (plan, error) = S.WorkPlanPolicy.Read(Input(i =>
        {
            i.StartTime = "9:30"; i.EndTime = "10:15"; i.ContactName = "  Anh Minh "; i.ContactPhone = "0905 123 456";
            i.Location = "12 Trần Phú, Nha Trang"; i.RemindDays = 1; i.RemindMinutes = 30;
        }));
        Assert.Null(error);
        Assert.Equal(new TimeOnly(9, 30), plan.StartTime);
        Assert.Equal("09:30–10:15", plan.TimeLabel);
        Assert.Equal("Anh Minh", plan.ContactName);
        Assert.StartsWith("https://www.google.com/maps/search/?api=1&query=12%20Tr", plan.MapLink);
        Assert.Contains("Trước 1 ngày", plan.ReminderLabel);

        Assert.True(S.WorkPlanPolicy.Read(Input(_ => { })).Plan.IsEmpty);                                     // an ordinary task
        Assert.NotNull(S.WorkPlanPolicy.Read(Input(i => { i.StartTime = "10:00"; i.EndTime = "09:00"; })).Error);
        Assert.NotNull(S.WorkPlanPolicy.Read(Input(i => i.StartTime = "25:00")).Error);
        Assert.NotNull(S.WorkPlanPolicy.Read(Input(i => { i.StartTime = "09:00"; i.DueDate = null; })).Error); // a time needs a day
        Assert.NotNull(S.WorkPlanPolicy.Read(Input(i => i.RemindMinutes = 30)).Error);                        // before the time needs a time
        Assert.NotNull(S.WorkPlanPolicy.Read(Input(i => i.RemindDays = 4)).Error);                            // only the offered choices
        Assert.NotNull(S.WorkPlanPolicy.Read(Input(i => i.ContactPhone = "abc")).Error);
        Assert.NotNull(S.WorkPlanPolicy.Read(Input(i => i.MapUrl = "javascript:alert(1)")).Error);            // web links only
        Assert.Equal("https://maps.app.goo.gl/x", S.WorkPlanPolicy.Read(Input(i => i.MapUrl = "https://maps.app.goo.gl/x")).Plan.MapLink);
    }

    [Fact]
    public void WatchersSkipTheOwnerAndCoWorkersAndEditImpliesWatching()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), owner = Guid.NewGuid();
        var i = new S.WorkTaskInput { WatcherIds = [a, owner], WatcherEditIds = [b], WatcherNotifyIds = [a] };
        var w = S.WorkPlanPolicy.Watchers(i, [owner]);
        Assert.Equal(2, w.Count);
        Assert.Contains((a, false, true), w);
        Assert.Contains((b, true, false), w);
        Assert.True(S.WorkTaskPolicy.CanEdit(false, false, false, watcherCanEdit: true));
        Assert.False(S.WorkTaskPolicy.CanEdit(false, false, false, watcherCanEdit: false));
    }

    [Fact]
    public void TheWeekStartsOnMondayAndADayListsAppointmentsByTime()
    {
        Assert.Equal(new DateOnly(2026, 12, 14), S.WorkPlanPolicy.WeekStart(new DateOnly(2026, 12, 20)));     // Sunday → Monday
        Assert.Equal(new DateOnly(2026, 12, 14), S.WorkPlanPolicy.WeekStart(new DateOnly(2026, 12, 14)));
        var day = new DateOnly(2026, 12, 16);
        S.WorkTaskRow Row(string title, TimeOnly? at, DateOnly? due) => new(Guid.NewGuid(), "CV1", title, "NEW", "NORMAL", null, due, Guid.NewGuid(), "An", null, 0,
            DateTime.UtcNow, null, 0, 0, false, 0, null, DateTime.UtcNow, null) { Plan = S.WorkPlan.None with { StartTime = at } };
        var items = new[]
        {
            new S.WorkPlanItem(Row("Không giờ", null, day), "OWNER"), new S.WorkPlanItem(Row("14h", new TimeOnly(14, 0), day), "OWNER"),
            new S.WorkPlanItem(Row("8h", new TimeOnly(8, 0), day), "WATCHER"), new S.WorkPlanItem(Row("Hôm khác", new TimeOnly(7, 0), day.AddDays(1)), "OWNER")
        };
        Assert.Equal(["8h", "14h", "Không giờ"], S.WorkPlanPolicy.OfDay(items, day).Select(x => x.Task.Title));
    }

    [Fact]
    public void RemindersAreClaimedOnceAndReachWatchersWhoWantThem()
    {
        var today = new DateOnly(2026, 12, 15);
        var r = new S.WorkPushReminder("DAYS", Guid.NewGuid(), "CV1", "Gặp khách", today.AddDays(1), new TimeOnly(9, 30), "Anh Minh", "12 Trần Phú", "Công ty A", null, Guid.NewGuid());
        var m = S.WorkPushPolicy.Reminder(r, today);
        Assert.Equal("Nhắc lịch: Gặp khách", m.Title);
        Assert.Equal("Ngày mai lúc 09:30 · gặp Anh Minh · Công ty A · tại 12 Trần Phú", m.Body);
        Assert.StartsWith("Sắp đến giờ hẹn (30 phút nữa)", S.WorkPushPolicy.Reminder(r with { Kind = "MINUTES", Minutes = 30, Day = today }, today).Title);

        Assert.Contains("INSERT dbo.WorkTaskReminders", S.WorkPushSql.Reminders);
        Assert.Contains("WHERE NOT EXISTS (SELECT 1 FROM dbo.WorkTaskReminders s", S.WorkPushSql.Reminders);  // once per day|time|lead
        Assert.Contains("w.Notify=1", S.WorkPushSql.Reminders);
        Assert.Contains("w.Notify=1", S.WorkPushSql.Activities);                                                 // changes reach watchers too
        Assert.Contains("p.UserId<>a.CreatedBy", S.WorkPushSql.Activities);
        Assert.Contains("WebPushSubscriptions s WHERE s.UserId=p.UserId", S.WorkPushSql.Reminders);
        Assert.DoesNotContain("STRING_AGG", S.WorkPushSql.Reminders);
    }

    [Fact]
    public void WatchersSeeTasksAndThePlanUsesTheSameVisibility()
    {
        Assert.Contains("dbo.WorkTaskWatchers vw WHERE vw.TaskId=t.Id AND vw.EmployeeId=@emp AND vw.IsActive=1", S.WorkTaskSql.Visible);
        Assert.Contains(S.WorkTaskSql.Visible, S.WorkTaskSql.Plan);
        Assert.Matches(@"SELECT TOP 1000\nt\.Id,t\.TaskNo", S.WorkTaskSql.Plan.Replace("\r", ""));
        Assert.DoesNotMatch(@"[A-Za-z0-9_)]WHERE\b|\bAND\(", S.WorkTaskSql.Plan);
        Assert.Contains("t.StartTime,t.EndTime,t.ContactName", S.WorkTaskSql.RowColumns);
    }

    [Fact]
    public void MigrationHasItsVerifyAndRollbackScripts()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "TAPortal.sln"))) root = Path.GetDirectoryName(root)!;
        var migration = File.ReadAllText(Path.Combine(root, "database", "migrations", "111-work-day-plan.sql"));
        Assert.Contains("DB_NAME() <> N'TAPortalSys'", migration);
        Assert.Contains("CREATE TABLE dbo.WorkTaskWatchers", migration);
        Assert.Contains("CREATE TABLE dbo.WorkTaskReminders", migration);
        Assert.Contains("VERIFY_STATUS", File.ReadAllText(Path.Combine(root, "database", "scripts", "207-verify-work-day-plan.sql")));
        Assert.Contains("DROP TABLE dbo.WorkTaskWatchers", File.ReadAllText(Path.Combine(root, "database", "scripts", "208-rollback-work-day-plan.sql")));
    }
}
