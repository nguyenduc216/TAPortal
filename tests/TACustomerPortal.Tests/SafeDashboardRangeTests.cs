using TACustomerPortal.Web.Services;

namespace TACustomerPortal.Tests;

// Operator 2026-12-15: the business figures are for the days chosen ("từ ngày đến ngày"), compared with as many days before.
public sealed class SafeDashboardRangeTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 3, 0, 0, DateTimeKind.Utc);   // 10:00 15/12 in Vietnam

    [Fact]
    public void TheChosenDaysAreComparedWithAsManyDaysRightBefore()
    {
        var r = DashboardRange.Parse("2026-12-01", "2026-12-10", Now);
        Assert.Equal((new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 10), 10), (r.From, r.To, r.Days));
        Assert.Equal((new DateOnly(2026, 11, 21), new DateOnly(2026, 11, 30)), (r.PrevFrom, r.PrevTo));
        // Vietnam midnight in UTC; the end is the start of the day after.
        Assert.Equal(new DateTime(2026, 11, 30, 17, 0, 0), r.FromUtc);
        Assert.Equal(new DateTime(2026, 12, 10, 17, 0, 0), r.ToUtc);
        Assert.Equal(new DateTime(2026, 11, 20, 17, 0, 0), r.PrevFromUtc);
    }

    [Fact]
    public void AMissingOrOddRangeFallsBackSafely()
    {
        var last30 = DashboardRange.Default(Now);
        Assert.Equal((new DateOnly(2026, 11, 16), new DateOnly(2026, 12, 15), 30), (last30.From, last30.To, last30.Days));
        Assert.Equal(last30, DashboardRange.Parse(null, null, Now));
        Assert.Equal(last30, DashboardRange.Parse("15/12/2026", "2026-12-15", Now));
        Assert.Equal(DashboardRange.Parse("2026-12-01", "2026-12-10", Now), DashboardRange.Parse("2026-12-10", "2026-12-01", Now));   // swapped
        Assert.Equal(new DateOnly(2026, 12, 15), DashboardRange.Parse("2026-12-01", "2027-01-31", Now).To);                       // not after today
        var year = DashboardRange.Parse("2020-01-01", "2026-12-15", Now);
        Assert.Equal(DashboardRange.MaxDays, year.Days);
        Assert.Contains(DashboardRange.Presets(Now), p => p.Label == "Tháng trước" && p.Range == new DashboardRange(new(2026, 11, 1), new(2026, 11, 30)));
    }
}
