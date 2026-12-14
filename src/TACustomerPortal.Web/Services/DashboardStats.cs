using Microsoft.Data.SqlClient;

namespace TACustomerPortal.Web.Services;

/// <summary>
/// Operator 2026-12-03: the overview shows how the business is doing (for OWNER / ADMIN): money received, paid orders,
/// customers and the ones who came back, money still open, e-invoices, recurring billing, best-selling products (each with
/// its own QR sale page) and, for the account owner with several workspaces, each branch side by side.
/// Money received = transfers matched to an order (MATCHED / RESOLVED) + payments recorded by hand, by the time they arrived.
/// </summary>
public sealed record DashboardStats(
    decimal Revenue30, decimal RevenuePrev30, decimal Revenue90,
    int PaidOrders30, int PaidOrdersPrev30, int PaidOrders90, decimal AverageOrder90,
    int Customers, int NewCustomers30, int BuyingCustomers90, int ReturningCustomers90, int RepeatOrders90,
    int OpenOrders, decimal OpenAmount, int ToReconcile, int MultiPaymentOrders90,
    int InvoicesIssued30, int InvoiceDrafts, int InvoicesFailed,
    int RecurringPlans, int RecurringRuns, int RecurringPaid, decimal RecurringAmount, decimal RecurringCollected,
    int Products, int ProductsWithQr,
    IReadOnlyList<DashboardWeek> Weeks, IReadOnlyList<DashboardProduct> TopProducts, IReadOnlyList<DashboardBranch> Branches)
{
    /// <summary>Operator 2026-12-15: the days shown (the "30" figures) and the same number of days before (the "Prev30" ones).</summary>
    public DashboardRange? Range { get; init; }

    /// <summary>Change against the period before, in percent; null when there is nothing to compare with.</summary>
    public static int? Change(decimal now, decimal before) => before <= 0 ? null : (int)Math.Round((now - before) * 100 / before);
    public int ReturningRate => BuyingCustomers90 == 0 ? 0 : (int)Math.Round(ReturningCustomers90 * 100m / BuyingCustomers90);
    public bool HasData => Revenue90 > 0 || PaidOrders90 > 0 || OpenOrders > 0;
}

/// <summary>Money received in one week (Monday, Vietnam time).</summary>
/// <summary>
/// Operator 2026-12-15: "chọn những ngày xem … 30 ngày trước đó … từ ngày đến ngày": the business figures for the days
/// <see cref="From"/> to <see cref="To"/> (Vietnam dates, both included), compared with the same number of days right before.
/// </summary>
public sealed record DashboardRange(DateOnly From, DateOnly To)
{
    public const int MaxDays = 366;
    private static readonly TimeSpan Vietnam = TimeSpan.FromHours(7);
    public int Days => To.DayNumber - From.DayNumber + 1;
    public DateOnly PrevFrom => From.AddDays(-Days);
    public DateOnly PrevTo => From.AddDays(-1);
    public DateTime FromUtc => Utc(From);
    /// <summary>Exclusive: 00:00 (Vietnam) of the day after <see cref="To"/>.</summary>
    public DateTime ToUtc => Utc(To.AddDays(1));
    public DateTime PrevFromUtc => Utc(PrevFrom);
    private static DateTime Utc(DateOnly d) => DateTime.SpecifyKind(d.ToDateTime(TimeOnly.MinValue) - Vietnam, DateTimeKind.Utc);
    public static DateOnly Today(DateTime utcNow) => DateOnly.FromDateTime(utcNow + Vietnam);

    /// <summary>The last 30 days, today included.</summary>
    public static DashboardRange Default(DateTime utcNow) => new(Today(utcNow).AddDays(-29), Today(utcNow));

    /// <summary>The quick choices above the figures: label and range.</summary>
    public static IReadOnlyList<(string Label, DashboardRange Range)> Presets(DateTime utcNow)
    {
        var t = Today(utcNow);
        var month = new DateOnly(t.Year, t.Month, 1);
        return
        [
            ("7 ngày", new(t.AddDays(-6), t)),
            ("30 ngày", Default(utcNow)),
            ("Tháng này", new(month, t)),
            ("Tháng trước", new(month.AddMonths(-1), month.AddDays(-1))),
            ("Năm nay", new(new DateOnly(t.Year, 1, 1), t)),
        ];
    }

    /// <summary>
    /// The range asked in the query (yyyy-MM-dd); the last 30 days when missing or unreadable. Swapped when reversed, the end
    /// never after today, at most <see cref="MaxDays"/> days (counted back from the end).
    /// </summary>
    public static DashboardRange Parse(string? from, string? to, DateTime utcNow)
    {
        const string f = "yyyy-MM-dd";
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        if (!DateOnly.TryParseExact(from, f, inv, System.Globalization.DateTimeStyles.None, out var a)
            || !DateOnly.TryParseExact(to, f, inv, System.Globalization.DateTimeStyles.None, out var b)) return Default(utcNow);
        if (a > b) (a, b) = (b, a);
        var today = Today(utcNow);
        if (b > today) b = today;
        if (a > b) a = b;
        if (b.DayNumber - a.DayNumber + 1 > MaxDays) a = b.AddDays(-(MaxDays - 1));
        return new(a, b);
    }
}

public sealed record DashboardWeek(DateTime Monday, decimal Amount);

public sealed record DashboardProduct(Guid Id, string Name, DateTime? ImageAt, string? SaleToken, bool SalePageOn, decimal Amount, decimal Quantity);

public sealed record DashboardBranch(Guid Id, string Name, bool IsCurrent, decimal Revenue30, decimal Revenue90, int PaidOrders90, int Customers);

public interface IDashboardStatsStore
{
    Task<DashboardStats> ReadAsync(Guid customerId, Guid userId, bool owner, DateTime utcNow, DashboardRange range, CancellationToken ct = default);
}

public sealed class SqlDashboardStatsStore(IConfiguration configuration) : IDashboardStatsStore
{
    public const int Weeks = 13;
    private static readonly TimeSpan Vietnam = TimeSpan.FromHours(7);

    /// <summary>Monday 00:00 (Vietnam) of the week holding <paramref name="utc"/>, as UTC.</summary>
    public static DateTime WeekStartUtc(DateTime utc)
    {
        var vn = (utc + Vietnam).Date;
        var back = ((int)vn.DayOfWeek + 6) % 7;
        return DateTime.SpecifyKind(vn.AddDays(-back) - Vietnam, DateTimeKind.Utc);
    }

    // Money received: matched transfers + hand-recorded payments of the workspace.
    private const string Pay = """
SELECT ISNULL(t.TransactionAt,t.ReceivedAt) AS At, t.Amount FROM dbo.PaymentTransactions t
 WHERE t.CustomerId={0} AND t.Direction='CREDIT' AND t.Status IN ('MATCHED','RESOLVED') AND t.OrderId IS NOT NULL
UNION ALL SELECT m.PaidAt, m.Amount FROM dbo.CustomerOrderManualPayments m WHERE m.CustomerId={0}
""";

    public async Task<DashboardStats> ReadAsync(Guid customerId, Guid userId, bool owner, DateTime utcNow, DashboardRange range, CancellationToken ct = default)
    {
        await using var cn = new SqlConnection(configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Configure Database__ConnectionString"));
        await cn.OpenAsync(ct);
        // The chosen days [d30, end) and as many days before [d60, d30); the "90 ngày" figures are the 90 days up to the end.
        var end = range.ToUtc;
        var d30 = range.FromUtc;
        var d60 = range.PrevFromUtc;
        var d90 = end.AddDays(-90);
        var w0 = WeekStartUtc(end.AddTicks(-1)).AddDays(-7 * (Weeks - 1));
        var vnNow = utcNow + Vietnam;
        var period = vnNow.Year * 100 + vnNow.Month;
        var pay = string.Format(System.Globalization.CultureInfo.InvariantCulture, Pay, "@c");
        await using var cmd = new SqlCommand($"""
SET NOCOUNT ON;
WITH pay AS ({pay})
SELECT ISNULL(SUM(CASE WHEN At>=@d30 THEN Amount END),0), ISNULL(SUM(CASE WHEN At>=@d60 AND At<@d30 THEN Amount END),0), ISNULL(SUM(CASE WHEN At>=@d90 THEN Amount END),0)
FROM pay WHERE At<@end;

SELECT ISNULL(SUM(CASE WHEN PaidAt>=@d30 THEN 1 END),0), ISNULL(SUM(CASE WHEN PaidAt>=@d60 AND PaidAt<@d30 THEN 1 END),0),
 ISNULL(SUM(CASE WHEN PaidAt>=@d90 THEN 1 END),0), ISNULL(AVG(CASE WHEN PaidAt>=@d90 THEN Amount END),0)
FROM dbo.CustomerOrders WHERE CustomerId=@c AND Status='PAID' AND PaidAt<@end;

SELECT (SELECT COUNT(*) FROM dbo.CustomerBuyers WHERE CustomerId=@c AND IsDeleted=0),
 (SELECT COUNT(*) FROM dbo.CustomerBuyers WHERE CustomerId=@c AND IsDeleted=0 AND CreatedAt>=@d30 AND CreatedAt<@end),
 (SELECT COUNT(DISTINCT ContactId) FROM dbo.CustomerOrders WHERE CustomerId=@c AND Status='PAID' AND PaidAt>=@d90 AND PaidAt<@end AND ContactId IS NOT NULL),
 (SELECT COUNT(*) FROM (SELECT ContactId FROM dbo.CustomerOrders WHERE CustomerId=@c AND Status='PAID' AND ContactId IS NOT NULL
   AND PaidAt<@end
   GROUP BY ContactId HAVING SUM(CASE WHEN PaidAt>=@d90 THEN 1 ELSE 0 END)>0 AND COUNT(*)>1) x),
 (SELECT COUNT(*) FROM dbo.CustomerOrders o WHERE o.CustomerId=@c AND o.Status='PAID' AND o.PaidAt>=@d90 AND o.PaidAt<@end AND o.ContactId IS NOT NULL
   AND EXISTS(SELECT 1 FROM dbo.CustomerOrders p WHERE p.CustomerId=@c AND p.ContactId=o.ContactId AND p.Status='PAID' AND p.PaidAt<o.PaidAt));

SELECT COUNT(*), ISNULL(SUM(Amount-PaidAmount),0) FROM dbo.CustomerOrders
 WHERE CustomerId=@c AND Status IN ('AWAITING_PAYMENT','PARTIALLY_PAID') AND (ExpiresAt IS NULL OR ExpiresAt>@now OR PaidAmount>0);
SELECT COUNT(*) FROM dbo.PaymentTransactions WHERE CustomerId=@c AND Direction='CREDIT' AND Status IN ('REVIEW','UNMATCHED');
SELECT COUNT(*) FROM dbo.CustomerOrders o WHERE o.CustomerId=@c AND o.CreatedAt>=@d90 AND o.CreatedAt<@end
 AND (SELECT COUNT(*) FROM dbo.PaymentTransactions t WHERE t.CustomerId=@c AND t.OrderId=o.Id AND t.Status IN ('MATCHED','RESOLVED'))>1;

SELECT ISNULL(SUM(CASE WHEN InvoiceStatus='ISSUED' AND InvoiceIssuedAt>=@d30 AND InvoiceIssuedAt<@end THEN 1 END),0), ISNULL(SUM(CASE WHEN InvoiceStatus='DRAFT' THEN 1 END),0),
 ISNULL(SUM(CASE WHEN InvoiceStatus='FAILED' THEN 1 END),0)
FROM dbo.CustomerOrders WHERE CustomerId=@c;

SELECT (SELECT COUNT(*) FROM dbo.CustomerRecurringPlans WHERE CustomerId=@c AND IsActive=1),
 COUNT(r.Id), ISNULL(SUM(CASE WHEN o.Status='PAID' THEN 1 END),0), ISNULL(SUM(o.Amount),0), ISNULL(SUM(o.PaidAmount),0)
FROM dbo.CustomerRecurringRuns r LEFT JOIN dbo.CustomerOrders o ON o.Id=r.OrderId AND o.CustomerId=r.CustomerId AND o.Status NOT IN ('CANCELLED')
WHERE r.CustomerId=@c AND r.Period=@period AND r.OrderId IS NOT NULL;

SELECT COUNT(*), ISNULL(SUM(CASE WHEN SalePageOn=1 THEN 1 END),0) FROM dbo.CustomerProducts WHERE CustomerId=@c AND IsActive=1;

WITH pay AS ({pay})
SELECT DATEDIFF(day,@w0,At)/7, SUM(Amount) FROM pay WHERE At>=@w0 AND At<@end GROUP BY DATEDIFF(day,@w0,At)/7;

SELECT TOP (5) p.Id,p.Name,p.ImageUpdatedAt,p.SaleToken,p.SalePageOn,SUM(l.AmountBeforeTax+l.TaxAmount),SUM(l.Quantity)
FROM dbo.CustomerOrderLines l JOIN dbo.CustomerOrders o ON o.Id=l.OrderId AND o.CustomerId=@c AND o.Status='PAID' AND o.PaidAt>=@d90 AND o.PaidAt<@end
JOIN dbo.CustomerProducts p ON p.Id=l.ProductId AND p.CustomerId=@c
GROUP BY p.Id,p.Name,p.ImageUpdatedAt,p.SaleToken,p.SalePageOn ORDER BY SUM(l.AmountBeforeTax+l.TaxAmount) DESC;

IF @owner=1
BEGIN
 DECLARE @acc uniqueidentifier = (SELECT COALESCE(ServiceAccountId,Id) FROM dbo.Customers WHERE Id=@c);
 SELECT c.Id,c.Name,
  ISNULL((SELECT SUM(x.Amount) FROM (SELECT ISNULL(t.TransactionAt,t.ReceivedAt) At,t.Amount FROM dbo.PaymentTransactions t WHERE t.CustomerId=c.Id AND t.Direction='CREDIT' AND t.Status IN ('MATCHED','RESOLVED') AND t.OrderId IS NOT NULL
     UNION ALL SELECT m.PaidAt,m.Amount FROM dbo.CustomerOrderManualPayments m WHERE m.CustomerId=c.Id) x WHERE x.At>=@d30 AND x.At<@end),0),
  ISNULL((SELECT SUM(x.Amount) FROM (SELECT ISNULL(t.TransactionAt,t.ReceivedAt) At,t.Amount FROM dbo.PaymentTransactions t WHERE t.CustomerId=c.Id AND t.Direction='CREDIT' AND t.Status IN ('MATCHED','RESOLVED') AND t.OrderId IS NOT NULL
     UNION ALL SELECT m.PaidAt,m.Amount FROM dbo.CustomerOrderManualPayments m WHERE m.CustomerId=c.Id) x WHERE x.At>=@d90 AND x.At<@end),0),
  (SELECT COUNT(*) FROM dbo.CustomerOrders o WHERE o.CustomerId=c.Id AND o.Status='PAID' AND o.PaidAt>=@d90 AND o.PaidAt<@end),
  (SELECT COUNT(*) FROM dbo.CustomerBuyers b WHERE b.CustomerId=c.Id AND b.IsDeleted=0)
 FROM dbo.Customers c
 WHERE (c.Id=@acc OR c.ServiceAccountId=@acc) AND c.IsDeleted=0
  AND EXISTS(SELECT 1 FROM dbo.CustomerPortalMemberships m WHERE m.CustomerId=c.Id AND m.UserId=@u AND m.IsActive=1)
 ORDER BY CASE WHEN c.Id=@acc THEN 0 ELSE 1 END, c.Name;
END
""", cn);
        cmd.Parameters.AddWithValue("@c", customerId);
        cmd.Parameters.AddWithValue("@u", userId);
        cmd.Parameters.AddWithValue("@owner", owner);
        cmd.Parameters.AddWithValue("@now", utcNow);   // what is open or waiting now
        cmd.Parameters.AddWithValue("@end", end);
        cmd.Parameters.AddWithValue("@d30", d30);
        cmd.Parameters.AddWithValue("@d60", d60);
        cmd.Parameters.AddWithValue("@d90", d90);
        cmd.Parameters.AddWithValue("@w0", w0);
        cmd.Parameters.AddWithValue("@period", period);
        await using var r = await cmd.ExecuteReaderAsync(ct);

        await r.ReadAsync(ct);
        decimal rev30 = r.GetDecimal(0), revPrev = r.GetDecimal(1), rev90 = r.GetDecimal(2);
        await r.NextResultAsync(ct); await r.ReadAsync(ct);
        int paid30 = r.GetInt32(0), paidPrev = r.GetInt32(1), paid90 = r.GetInt32(2); decimal avg = r.GetDecimal(3);
        await r.NextResultAsync(ct); await r.ReadAsync(ct);
        int customers = r.GetInt32(0), new30 = r.GetInt32(1), buying = r.GetInt32(2), returning = r.GetInt32(3), repeat = r.GetInt32(4);
        await r.NextResultAsync(ct); await r.ReadAsync(ct);
        int open = r.GetInt32(0); decimal openAmount = r.GetDecimal(1);
        await r.NextResultAsync(ct); await r.ReadAsync(ct);
        int reconcile = r.GetInt32(0);
        await r.NextResultAsync(ct); await r.ReadAsync(ct);
        int multi = r.GetInt32(0);
        await r.NextResultAsync(ct); await r.ReadAsync(ct);
        int issued = r.GetInt32(0), drafts = r.GetInt32(1), failed = r.GetInt32(2);
        await r.NextResultAsync(ct); await r.ReadAsync(ct);
        int plans = r.GetInt32(0), runs = r.GetInt32(1), runsPaid = r.GetInt32(2); decimal runAmount = r.GetDecimal(3), runPaid = r.GetDecimal(4);
        await r.NextResultAsync(ct); await r.ReadAsync(ct);
        int products = r.GetInt32(0), withQr = r.GetInt32(1);
        await r.NextResultAsync(ct);
        var weekly = new decimal[Weeks];
        while (await r.ReadAsync(ct)) { var i = r.GetInt32(0); if (i is >= 0 and < Weeks) weekly[i] = r.GetDecimal(1); }
        var weeks = Enumerable.Range(0, Weeks).Select(i => new DashboardWeek((w0 + Vietnam).AddDays(7 * i), weekly[i])).ToList();
        await r.NextResultAsync(ct);
        var top = new List<DashboardProduct>();
        while (await r.ReadAsync(ct))
            top.Add(new(r.GetGuid(0), r.GetString(1), r.IsDBNull(2) ? null : DateTime.SpecifyKind(r.GetDateTime(2), DateTimeKind.Utc), r.IsDBNull(3) ? null : r.GetString(3),
                r.GetBoolean(4), r.GetDecimal(5), r.GetDecimal(6)));
        var branches = new List<DashboardBranch>();
        if (owner && await r.NextResultAsync(ct))
            while (await r.ReadAsync(ct))
                branches.Add(new(r.GetGuid(0), r.GetString(1), r.GetGuid(0) == customerId, r.GetDecimal(2), r.GetDecimal(3), r.GetInt32(4), r.GetInt32(5)));
        return new(rev30, revPrev, rev90, paid30, paidPrev, paid90, avg, customers, new30, buying, returning, repeat, open, openAmount, reconcile, multi,
            issued, drafts, failed, plans, runs, runsPaid, runAmount, runPaid, products, withQr, weeks, top, branches) { Range = range };
    }
}
