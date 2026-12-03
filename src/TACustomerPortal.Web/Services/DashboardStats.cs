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
    /// <summary>Change against the 30 days before, in percent; null when there is nothing to compare with.</summary>
    public static int? Change(decimal now, decimal before) => before <= 0 ? null : (int)Math.Round((now - before) * 100 / before);
    public int ReturningRate => BuyingCustomers90 == 0 ? 0 : (int)Math.Round(ReturningCustomers90 * 100m / BuyingCustomers90);
    public bool HasData => Revenue90 > 0 || PaidOrders90 > 0 || OpenOrders > 0;
}

/// <summary>Money received in one week (Monday, Vietnam time).</summary>
public sealed record DashboardWeek(DateTime Monday, decimal Amount);

public sealed record DashboardProduct(Guid Id, string Name, DateTime? ImageAt, string? SaleToken, bool SalePageOn, decimal Amount, decimal Quantity);

public sealed record DashboardBranch(Guid Id, string Name, bool IsCurrent, decimal Revenue30, decimal Revenue90, int PaidOrders90, int Customers);

public interface IDashboardStatsStore
{
    Task<DashboardStats> ReadAsync(Guid customerId, Guid userId, bool owner, DateTime utcNow, CancellationToken ct = default);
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

    public async Task<DashboardStats> ReadAsync(Guid customerId, Guid userId, bool owner, DateTime utcNow, CancellationToken ct = default)
    {
        await using var cn = new SqlConnection(configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Configure Database__ConnectionString"));
        await cn.OpenAsync(ct);
        var d30 = utcNow.AddDays(-30);
        var d60 = utcNow.AddDays(-60);
        var d90 = utcNow.AddDays(-90);
        var w0 = WeekStartUtc(utcNow).AddDays(-7 * (Weeks - 1));
        var vnNow = utcNow + Vietnam;
        var period = vnNow.Year * 100 + vnNow.Month;
        var pay = string.Format(System.Globalization.CultureInfo.InvariantCulture, Pay, "@c");
        await using var cmd = new SqlCommand($"""
SET NOCOUNT ON;
WITH pay AS ({pay})
SELECT ISNULL(SUM(CASE WHEN At>=@d30 THEN Amount END),0), ISNULL(SUM(CASE WHEN At>=@d60 AND At<@d30 THEN Amount END),0), ISNULL(SUM(CASE WHEN At>=@d90 THEN Amount END),0)
FROM pay WHERE At<=@now;

SELECT ISNULL(SUM(CASE WHEN PaidAt>=@d30 THEN 1 END),0), ISNULL(SUM(CASE WHEN PaidAt>=@d60 AND PaidAt<@d30 THEN 1 END),0),
 ISNULL(SUM(CASE WHEN PaidAt>=@d90 THEN 1 END),0), ISNULL(AVG(CASE WHEN PaidAt>=@d90 THEN Amount END),0)
FROM dbo.CustomerOrders WHERE CustomerId=@c AND Status='PAID';

SELECT (SELECT COUNT(*) FROM dbo.CustomerBuyers WHERE CustomerId=@c AND IsDeleted=0),
 (SELECT COUNT(*) FROM dbo.CustomerBuyers WHERE CustomerId=@c AND IsDeleted=0 AND CreatedAt>=@d30),
 (SELECT COUNT(DISTINCT ContactId) FROM dbo.CustomerOrders WHERE CustomerId=@c AND Status='PAID' AND PaidAt>=@d90 AND ContactId IS NOT NULL),
 (SELECT COUNT(*) FROM (SELECT ContactId FROM dbo.CustomerOrders WHERE CustomerId=@c AND Status='PAID' AND ContactId IS NOT NULL
   GROUP BY ContactId HAVING SUM(CASE WHEN PaidAt>=@d90 THEN 1 ELSE 0 END)>0 AND COUNT(*)>1) x),
 (SELECT COUNT(*) FROM dbo.CustomerOrders o WHERE o.CustomerId=@c AND o.Status='PAID' AND o.PaidAt>=@d90 AND o.ContactId IS NOT NULL
   AND EXISTS(SELECT 1 FROM dbo.CustomerOrders p WHERE p.CustomerId=@c AND p.ContactId=o.ContactId AND p.Status='PAID' AND p.PaidAt<o.PaidAt));

SELECT COUNT(*), ISNULL(SUM(Amount-PaidAmount),0) FROM dbo.CustomerOrders
 WHERE CustomerId=@c AND Status IN ('AWAITING_PAYMENT','PARTIALLY_PAID') AND (ExpiresAt IS NULL OR ExpiresAt>@now OR PaidAmount>0);
SELECT COUNT(*) FROM dbo.PaymentTransactions WHERE CustomerId=@c AND Direction='CREDIT' AND Status IN ('REVIEW','UNMATCHED');
SELECT COUNT(*) FROM dbo.CustomerOrders o WHERE o.CustomerId=@c AND o.CreatedAt>=@d90
 AND (SELECT COUNT(*) FROM dbo.PaymentTransactions t WHERE t.CustomerId=@c AND t.OrderId=o.Id AND t.Status IN ('MATCHED','RESOLVED'))>1;

SELECT ISNULL(SUM(CASE WHEN InvoiceStatus='ISSUED' AND InvoiceIssuedAt>=@d30 THEN 1 END),0), ISNULL(SUM(CASE WHEN InvoiceStatus='DRAFT' THEN 1 END),0),
 ISNULL(SUM(CASE WHEN InvoiceStatus='FAILED' THEN 1 END),0)
FROM dbo.CustomerOrders WHERE CustomerId=@c;

SELECT (SELECT COUNT(*) FROM dbo.CustomerRecurringPlans WHERE CustomerId=@c AND IsActive=1),
 COUNT(r.Id), ISNULL(SUM(CASE WHEN o.Status='PAID' THEN 1 END),0), ISNULL(SUM(o.Amount),0), ISNULL(SUM(o.PaidAmount),0)
FROM dbo.CustomerRecurringRuns r LEFT JOIN dbo.CustomerOrders o ON o.Id=r.OrderId AND o.CustomerId=r.CustomerId AND o.Status NOT IN ('CANCELLED')
WHERE r.CustomerId=@c AND r.Period=@period AND r.OrderId IS NOT NULL;

SELECT COUNT(*), ISNULL(SUM(CASE WHEN SalePageOn=1 THEN 1 END),0) FROM dbo.CustomerProducts WHERE CustomerId=@c AND IsActive=1;

WITH pay AS ({pay})
SELECT DATEDIFF(day,@w0,At)/7, SUM(Amount) FROM pay WHERE At>=@w0 AND At<=@now GROUP BY DATEDIFF(day,@w0,At)/7;

SELECT TOP (5) p.Id,p.Name,p.ImageUpdatedAt,p.SaleToken,p.SalePageOn,SUM(l.AmountBeforeTax+l.TaxAmount),SUM(l.Quantity)
FROM dbo.CustomerOrderLines l JOIN dbo.CustomerOrders o ON o.Id=l.OrderId AND o.CustomerId=@c AND o.Status='PAID' AND o.PaidAt>=@d90
JOIN dbo.CustomerProducts p ON p.Id=l.ProductId AND p.CustomerId=@c
GROUP BY p.Id,p.Name,p.ImageUpdatedAt,p.SaleToken,p.SalePageOn ORDER BY SUM(l.AmountBeforeTax+l.TaxAmount) DESC;

IF @owner=1
BEGIN
 DECLARE @acc uniqueidentifier = (SELECT COALESCE(ServiceAccountId,Id) FROM dbo.Customers WHERE Id=@c);
 SELECT c.Id,c.Name,
  ISNULL((SELECT SUM(x.Amount) FROM (SELECT ISNULL(t.TransactionAt,t.ReceivedAt) At,t.Amount FROM dbo.PaymentTransactions t WHERE t.CustomerId=c.Id AND t.Direction='CREDIT' AND t.Status IN ('MATCHED','RESOLVED') AND t.OrderId IS NOT NULL
     UNION ALL SELECT m.PaidAt,m.Amount FROM dbo.CustomerOrderManualPayments m WHERE m.CustomerId=c.Id) x WHERE x.At>=@d30 AND x.At<=@now),0),
  ISNULL((SELECT SUM(x.Amount) FROM (SELECT ISNULL(t.TransactionAt,t.ReceivedAt) At,t.Amount FROM dbo.PaymentTransactions t WHERE t.CustomerId=c.Id AND t.Direction='CREDIT' AND t.Status IN ('MATCHED','RESOLVED') AND t.OrderId IS NOT NULL
     UNION ALL SELECT m.PaidAt,m.Amount FROM dbo.CustomerOrderManualPayments m WHERE m.CustomerId=c.Id) x WHERE x.At>=@d90 AND x.At<=@now),0),
  (SELECT COUNT(*) FROM dbo.CustomerOrders o WHERE o.CustomerId=c.Id AND o.Status='PAID' AND o.PaidAt>=@d90),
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
        cmd.Parameters.AddWithValue("@now", utcNow);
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
            issued, drafts, failed, plans, runs, runsPaid, runAmount, runPaid, products, withQr, weeks, top, branches);
    }
}
