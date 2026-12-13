using System.Globalization;
using System.Text.RegularExpressions;

namespace TAPortal.Web.Services;

// Lịch hẹn và kế hoạch ngày (operator 2026-12-14, migration 111): a task may carry an appointment on its DueDate - time,
// whom to meet, where (with a Google Maps link) and when to be reminded - and watchers (người theo dõi) who see it, get its
// notifications and, when allowed, edit it. "Kế hoạch ngày" (/Work/Plan) lists them by day and hour.

/// <summary>The appointment part of a task; every field optional (None for an ordinary task).</summary>
public sealed record WorkPlan(TimeOnly? StartTime, TimeOnly? EndTime, string? ContactName, string? ContactPhone, string? Location, string? MapUrl,
    int? RemindDays, int? RemindMinutes)
{
    public static readonly WorkPlan None = new(null, null, null, null, null, null, null, null);

    public bool IsEmpty => this == None;
    public bool HasTime => StartTime is not null;
    public bool HasPlace => Location is not null || MapUrl is not null;
    public bool HasReminder => RemindDays is not null || RemindMinutes is not null;

    public string? TimeLabel => StartTime is TimeOnly s ? s.ToString("HH:mm", CultureInfo.InvariantCulture) + (EndTime is TimeOnly e ? "–" + e.ToString("HH:mm", CultureInfo.InvariantCulture) : "") : null;

    /// <summary>The link of the "Bản đồ" button: the pasted Google Maps link, or a Google Maps search for the address.</summary>
    public string? MapLink => WorkPlanPolicy.MapLink(Location, MapUrl);

    /// <summary>An embeddable map of the address (no API key needed); null without an address.</summary>
    public string? MapEmbed => Location is null ? null : "https://maps.google.com/maps?output=embed&q=" + Uri.EscapeDataString(Location);

    public string? ReminderLabel
    {
        get
        {
            var parts = new List<string>();
            if (RemindDays is int d) parts.Add(WorkPlanPolicy.RemindDaysLabel(d));
            if (RemindMinutes is int m) parts.Add(WorkPlanPolicy.RemindMinutesLabel(m));
            return parts.Count == 0 ? null : string.Join(" · ", parts);
        }
    }
}

/// <summary>One watcher of a task.</summary>
public sealed record WorkWatcher(Guid EmployeeId, string Code, string Name, bool CanEdit, bool Notify);

/// <summary>A row of "Kế hoạch ngày": the task, the actor's role in it (OWNER / MEMBER / WATCHER / CREATOR / VIEW_ALL).</summary>
public sealed record WorkPlanItem(WorkTaskRow Task, string Role);

public static class WorkPlanPolicy
{
    public const int ContactMax = 200, PhoneMax = 30, LocationMax = 300, MapUrlMax = 500;
    public const string WatchOnly = "Bạn đang theo dõi công việc này (chỉ xem); nhờ người giao việc cho quyền sửa nếu cần cập nhật.";

    /// <summary>The timeline line written when the appointment part changes.</summary>
    public static string ChangeNote(WorkPlan p) => p.IsEmpty ? "Bỏ lịch hẹn" :
        "Cập nhật lịch hẹn" + (p.TimeLabel is string t ? " · " + t : "") + (p.ContactName is string c ? " · gặp " + c : "") + (p.Location is string l ? " · " + l : "");
    public static readonly IReadOnlyList<int> RemindDayChoices = [0, 1, 2, 3, 5, 7, 14, 30];
    public static readonly IReadOnlyList<int> RemindMinuteChoices = [15, 30, 60, 120, 240];

    public static string RemindDaysLabel(int d) => d == 0 ? "Sáng cùng ngày" : $"Trước {d} ngày";
    public static string RemindMinutesLabel(int m) => m % 60 == 0 ? $"Trước giờ hẹn {m / 60} giờ" : $"Trước giờ hẹn {m} phút";

    public static string RoleLabel(string role) => role switch
    {
        "OWNER" => "Bạn phụ trách", "MEMBER" => "Bạn cùng làm", "WATCHER" => "Bạn theo dõi", "CREATOR" => "Bạn giao", _ => "Giám sát"
    };

    private static readonly Regex Phone = new(@"^[0-9+()\-. ]{6,30}$", RegexOptions.CultureInvariant);

    public static TimeOnly? ParseTime(string? value) =>
        TimeOnly.TryParseExact((value ?? "").Trim(), ["HH:mm", "H:mm", "HH:mm:ss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)
            ? new TimeOnly(t.Hour, t.Minute) : null;

    public static string? MapLink(string? location, string? mapUrl) =>
        mapUrl ?? (location is null ? null : "https://www.google.com/maps/search/?api=1&query=" + Uri.EscapeDataString(location));

    /// <summary>Only web links (a Google Maps share link or any http/https page) are kept, never javascript: or data:.</summary>
    public static bool IsWebLink(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp) && !string.IsNullOrEmpty(u.Host);

    /// <summary>The cleaned plan of an input, or the message of the first invalid field.</summary>
    public static (WorkPlan Plan, string? Error) Read(WorkTaskInput i)
    {
        TimeOnly? start = null, end = null;
        if (!string.IsNullOrWhiteSpace(i.StartTime) && (start = ParseTime(i.StartTime)) is null) return (WorkPlan.None, "Giờ hẹn không hợp lệ.");
        if (!string.IsNullOrWhiteSpace(i.EndTime) && (end = ParseTime(i.EndTime)) is null) return (WorkPlan.None, "Giờ kết thúc không hợp lệ.");
        if (end is not null && start is null) return (WorkPlan.None, "Vui lòng nhập giờ bắt đầu trước giờ kết thúc.");
        if (end is TimeOnly e && start is TimeOnly s && e <= s) return (WorkPlan.None, "Giờ kết thúc phải sau giờ bắt đầu.");
        var contact = WorkTaskPolicy.Clean(i.ContactName, int.MaxValue);
        if (contact?.Length > ContactMax) return (WorkPlan.None, $"Tên người gặp tối đa {ContactMax} ký tự.");
        var phone = WorkTaskPolicy.Clean(i.ContactPhone, int.MaxValue);
        if (phone is not null && !Phone.IsMatch(phone)) return (WorkPlan.None, "Số điện thoại không hợp lệ.");
        var location = WorkTaskPolicy.Clean(i.Location, int.MaxValue);
        if (location?.Length > LocationMax) return (WorkPlan.None, $"Địa điểm tối đa {LocationMax} ký tự.");
        var map = WorkTaskPolicy.Clean(i.MapUrl, int.MaxValue);
        if (map is not null && (map.Length > MapUrlMax || !IsWebLink(map))) return (WorkPlan.None, "Link bản đồ phải là đường dẫn web (https://...).");
        int? days = i.RemindDays is int d && RemindDayChoices.Contains(d) ? d : null;
        int? minutes = i.RemindMinutes is int m && RemindMinuteChoices.Contains(m) ? m : null;
        if (i.RemindDays is not null && days is null || i.RemindMinutes is not null && minutes is null) return (WorkPlan.None, "Thời điểm nhắc không hợp lệ.");
        if ((start is not null || days is not null) && i.DueDate is null) return (WorkPlan.None, "Vui lòng chọn ngày hẹn (ô Hạn / ngày hẹn) cho lịch hẹn hoặc lời nhắc.");
        if (minutes is not null && start is null) return (WorkPlan.None, "Nhắc trước giờ hẹn cần có giờ hẹn.");
        return (new WorkPlan(start, end, contact, phone, location, map, days, minutes), null);
    }

    /// <summary>Watchers chosen in the form: (employee, can edit, notify); "được sửa" / "nhận thông báo" imply "theo dõi".</summary>
    public static IReadOnlyList<(Guid Employee, bool CanEdit, bool Notify)> Watchers(WorkTaskInput i, IEnumerable<Guid> exclude)
    {
        var skip = exclude.ToHashSet();
        var edit = i.WatcherEditIds.ToHashSet();
        var notify = i.WatcherNotifyIds.ToHashSet();
        return i.WatcherIds.Concat(edit).Where(e => e != Guid.Empty && !skip.Contains(e)).Distinct()
            .Select(e => (e, edit.Contains(e), notify.Contains(e))).ToList();
    }

    /// <summary>Monday of the week of a day (the week strip of "Kế hoạch ngày").</summary>
    public static DateOnly WeekStart(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    public static string DayName(DateOnly day) => day.DayOfWeek switch
    {
        DayOfWeek.Monday => "Thứ 2", DayOfWeek.Tuesday => "Thứ 3", DayOfWeek.Wednesday => "Thứ 4", DayOfWeek.Thursday => "Thứ 5",
        DayOfWeek.Friday => "Thứ 6", DayOfWeek.Saturday => "Thứ 7", _ => "Chủ nhật"
    };

    /// <summary>The day of a plan row: its DueDate (ngày hẹn), else its start date.</summary>
    public static DateOnly? DayOf(WorkTaskRow t) => t.DueDate ?? t.StartDate;

    /// <summary>Items of one day: appointments by time, then the day's tasks without a time (open first).</summary>
    public static IReadOnlyList<WorkPlanItem> OfDay(IEnumerable<WorkPlanItem> items, DateOnly day) =>
        items.Where(x => DayOf(x.Task) == day)
            .OrderBy(x => x.Task.Plan.StartTime is null ? 1 : 0).ThenBy(x => x.Task.Plan.StartTime)
            .ThenBy(x => x.Task.IsOpen ? 0 : 1).ThenBy(x => x.Task.Title, StringComparer.CurrentCulture).ToList();
}
