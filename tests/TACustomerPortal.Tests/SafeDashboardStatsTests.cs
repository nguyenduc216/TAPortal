using TACustomerPortal.Web.Services;

namespace TACustomerPortal.Tests;

// Operator 2026-12-03: business figures on the overview and every transfer of an order listed on its page.
public sealed class SafeDashboardStatsTests
{
    private static string Web()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "TAPortal.sln"))) dir = dir.Parent;
        return Path.Combine(dir?.FullName ?? throw new InvalidOperationException("TAPortal.sln not found"), "src", "TACustomerPortal.Web");
    }

    [Theory]
    [InlineData("2026-12-03T09:00:00Z", "2026-11-29T17:00:00Z")]   // Thursday 16:00 VN → Monday 30/11 00:00 VN
    [InlineData("2026-11-29T18:30:00Z", "2026-11-29T17:00:00Z")]   // Monday 01:30 VN (still Sunday in UTC)
    [InlineData("2026-11-29T16:59:00Z", "2026-11-22T17:00:00Z")]   // Sunday 23:59 VN
    public void WeeksStartOnMondayVietnamTime(string utc, string expected)
    {
        var start = SqlDashboardStatsStore.WeekStartUtc(DateTime.Parse(utc, null, System.Globalization.DateTimeStyles.AdjustToUniversal));
        Assert.Equal(DateTime.Parse(expected, null, System.Globalization.DateTimeStyles.AdjustToUniversal), start);
        Assert.Equal(DayOfWeek.Monday, start.AddHours(7).DayOfWeek);
    }

    [Fact]
    public void ChangeIsAgainstThePreviousPeriod()
    {
        Assert.Equal(25, DashboardStats.Change(125, 100));
        Assert.Equal(-50, DashboardStats.Change(50, 100));
        Assert.Null(DashboardStats.Change(10, 0));
    }

    [Fact]
    public void OverviewShowsTheBusinessFiguresToManagersOnly()
    {
        var controller = File.ReadAllText(Path.Combine(Web(), "Controllers", "DashboardController.cs"));
        Assert.Contains("ViewData[\"Stats\"] = await StatsAsync(current, range)", controller);
        Assert.Matches(@"if \(CustomerAreaController\.CanManage\(current\)\)\s*\{[^}]*StatsAsync", controller);
        var view = File.ReadAllText(Path.Combine(Web(), "Views", "Dashboard", "_BusinessStats.cshtml"));
        foreach (var kpi in new[] { "revenue", "orders", "customers", "returning", "open", "reconcile", "multi", "invoices", "recurring", "products" })
            Assert.Contains($"data-cp-kpi=\"{kpi}\"", view);
        Assert.Contains("data-cp-branches", view);
        Assert.Contains("/qr.png", view);
        Assert.Contains("data-cp-biz-range", view);   // operator 2026-12-15: from / to dates
    }

    [Fact]
    public void OrderPageListsEveryTransfer()
    {
        var view = File.ReadAllText(Path.Combine(Web(), "Views", "Orders", "Details.cshtml"));
        Assert.Contains("data-cp-payments", view);
        Assert.Contains("data-cp-payment-row", view);
        Assert.Contains("Các lần thanh toán", view);
    }
}
