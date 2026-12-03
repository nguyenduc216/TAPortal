using System.Globalization;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace TAPortal.Shared;

// SERVICE-PACKAGES phase 2 (operator 2026-12-03): the usage ledger. Every incoming transaction (credit) on a bank account
// connected by a company is counted once, whether or not it matched an order: it takes one transaction from the company's
// oldest-expiring paid lot; with none left it is overage at the current plan's price (Tiêu chuẩn, Doanh nghiệp) or
// NO_QUOTA (Cơ bản, or no plan). A company set unlimited by T.A is recorded as UNLIMITED and never counted.
// Transactions received before migration 093 are not counted (dbo.ServiceUsageState.StartTransactionId).

public static class ServiceUsageKind
{
    public const string Quota = "QUOTA", Overage = "OVERAGE", Unlimited = "UNLIMITED", NoQuota = "NO_QUOTA";

    public static string Label(string kind) => kind switch
    {
        Quota => "Trong gói",
        Overage => "Vượt gói",
        Unlimited => "Không giới hạn",
        NoQuota => "Hết lượt",
        _ => kind
    };

    public static string Tone(string kind) => kind switch { Quota => "success", Overage => "warning", NoQuota => "danger", _ => "soft" };
}

/// <summary>One counted transaction as the company sees it.</summary>
public sealed record ServiceUsageEntry(long Id, DateTime CreatedAtUtc, long PaymentTransactionId, string Kind, decimal UnitPrice, int? RemainingAfter,
    decimal Amount, string? AccountNumber, string? OrderNo, string? PurchaseNo, DateTime? TransactionAtUtc, string? Workspace = null);

/// <summary>Counts of one month (Vietnam time).</summary>
public sealed record ServiceUsageMonth(int Year, int Month, int Quota, int Overage, int NoQuota, int Unlimited, decimal OverageAmount)
{
    public int Total => Quota + Overage + NoQuota + Unlimited;
}

/// <summary>
/// What counting one transaction did: its kind, the transactions left and bought in the active lots afterwards, the latest
/// paid purchase (alerts are sent once per purchase and threshold) and the current plan's overage price.
/// </summary>
public sealed record ServiceUsageResult(Guid CustomerId, string Kind, int Remaining, int Total, Guid? BasisPurchaseId, decimal? OveragePrice, string? PlanName);

public sealed record ServiceUsageOwner(string Name, string? Email, string? Phone);

public static class ServiceUsageRules
{
    /// <summary>Alert thresholds in percent of the transactions bought (operator: 20% and 5%), and 0 when none is left.</summary>
    public static readonly IReadOnlyList<int> Thresholds = [20, 5, 0];

    /// <summary>The lowest threshold reached (0 when nothing is left), or null above 20% or without any lot.</summary>
    public static int? Threshold(int remaining, int total)
    {
        if (total <= 0) return null;
        if (remaining <= 0) return 0;
        if (remaining * 100L <= 5L * total) return 5;
        if (remaining * 100L <= 20L * total) return 20;
        return null;
    }

    public static string Subject(int threshold) => threshold == 0
        ? "Hóa đơn tự động - Đã hết lượt giao dịch trong gói"
        : $"Hóa đơn tự động - Lượt giao dịch còn dưới {threshold}%";

    /// <summary>The alert text (email body and Zalo message), speaking as Hóa đơn tự động.</summary>
    public static string Text(int threshold, string company, int remaining, int total, decimal? overagePrice)
    {
        var n = (int v) => v.ToString("#,##0", CultureInfo.GetCultureInfo("vi-VN"));
        var head = threshold == 0
            ? $"Doanh nghiệp {company} đã dùng hết {n(total)} lượt giao dịch trong gói dịch vụ Hóa đơn tự động."
            : $"Doanh nghiệp {company} còn {n(remaining)}/{n(total)} lượt giao dịch trong gói dịch vụ Hóa đơn tự động (dưới {threshold}%).";
        var then = overagePrice is decimal p
            ? $"Khi hết lượt, mỗi giao dịch tiền về được tính phí vượt gói {ServicePackageRules.Money(p)} và cộng vào phiếu thu cuối tháng."
            : "Khi hết lượt, hệ thống tạm dừng đồng bộ giao dịch tiền về: khách vẫn chuyển khoản được nhưng đơn hàng không tự xác nhận đã thanh toán cho tới khi mua thêm gói.";
        return head + "\n" + then + "\nMua thêm gói tại mục Gói dịch vụ trên Hóa đơn tự động.\n\nhoadontudong.vn - 1 sản phẩm của Tư vấn giải pháp T.A";
    }
}

public interface IServiceUsageStore
{
    /// <summary>Credit transactions with a company, received after the counting started and not counted yet, oldest first.</summary>
    Task<IReadOnlyList<(long TransactionId, Guid CustomerId)>> PendingAsync(int max, CancellationToken ct = default);

    /// <summary>Counts one transaction in one database transaction; null when it was already counted.</summary>
    Task<ServiceUsageResult?> MeterAsync(long transactionId, Guid customerId, CancellationToken ct = default);

    /// <summary>Records that an alert is being sent; false when it was already sent for this purchase and threshold.</summary>
    Task<bool> ClaimAlertAsync(Guid customerId, int threshold, Guid basisPurchaseId, CancellationToken ct = default);

    Task<string> CustomerNameAsync(Guid customerId, CancellationToken ct = default);

    /// <summary>The active owners of the company with their email and phone.</summary>
    Task<IReadOnlyList<ServiceUsageOwner>> OwnersAsync(Guid customerId, CancellationToken ct = default);

    Task<IReadOnlyList<ServiceUsageEntry>> EntriesAsync(Guid customerId, int take = 50, CancellationToken ct = default);

    /// <summary>The last <paramref name="months"/> months that have entries, newest first.</summary>
    Task<IReadOnlyList<ServiceUsageMonth>> MonthsAsync(Guid customerId, int months = 6, CancellationToken ct = default);
}

public sealed class SqlServiceUsageStore(IConfiguration configuration, TimeProvider clock) : IServiceUsageStore
{
    private async Task<SqlConnection> Open(CancellationToken ct)
    {
        var cn = new SqlConnection(configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Configure Database__ConnectionString"));
        await cn.OpenAsync(ct);
        return cn;
    }

    /// <summary>Whether migration 093 is applied (the pages show nothing before it, the meter waits).</summary>
    private static async Task<bool> ReadyAsync(SqlConnection cn, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT CASE WHEN OBJECT_ID(N'dbo.ServiceUsageEntries',N'U') IS NULL THEN 0 ELSE 1 END", cn);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) == 1;
    }

    public async Task<IReadOnlyList<(long TransactionId, Guid CustomerId)>> PendingAsync(int max, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        if (!await ReadyAsync(cn, ct)) return [];
        await using var cmd = new SqlCommand("""
SELECT TOP (@max) t.Id,t.CustomerId FROM dbo.PaymentTransactions t
WHERE t.Direction='CREDIT' AND t.CustomerId IS NOT NULL
 AND t.Id>(SELECT StartTransactionId FROM dbo.ServiceUsageState WHERE Id=1)
 AND NOT EXISTS(SELECT 1 FROM dbo.ServiceUsageEntries e WHERE e.PaymentTransactionId=t.Id)
ORDER BY t.Id
""", cn);
        cmd.Parameters.AddWithValue("@max", max);
        var list = new List<(long, Guid)>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) list.Add((r.GetInt64(0), r.GetGuid(1)));
        return list;
    }

    public async Task<ServiceUsageResult?> MeterAsync(long transactionId, Guid customerId, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        // The lot is locked (UPDLOCK) so two meters never take the same transaction; the unique index on PaymentTransactionId
        // makes a second count of one transaction impossible.
        await using var cmd = new SqlCommand("""
SET XACT_ABORT ON;
BEGIN TRAN;
IF EXISTS(SELECT 1 FROM dbo.ServiceUsageEntries WITH (UPDLOCK,HOLDLOCK) WHERE PaymentTransactionId=@tx) BEGIN ROLLBACK; RETURN; END
DECLARE @kind varchar(20), @lot uniqueidentifier, @price decimal(18,0)=0, @planPrice decimal(18,0), @planName nvarchar(200), @unl bit=0, @amount decimal(18,0);
SELECT @amount=Amount FROM dbo.PaymentTransactions WHERE Id=@tx AND CustomerId=@c AND Direction='CREDIT';
IF @amount IS NULL BEGIN ROLLBACK; RETURN; END
-- Phase 5: the packages belong to the service account (the account's first workspace) and every workspace shares them.
DECLARE @acc uniqueidentifier = COALESCE((SELECT ServiceAccountId FROM dbo.Customers WHERE Id=@c),@c);
IF COL_LENGTH(N'dbo.Customers',N'UnlimitedTransactions') IS NOT NULL
 EXEC sp_executesql N'SELECT @u=ISNULL(UnlimitedTransactions,0) FROM dbo.Customers WHERE Id=@c', N'@c uniqueidentifier,@u bit OUTPUT', @c=@acc, @u=@unl OUTPUT;
SELECT TOP 1 @planPrice=OverageUnitPrice,@planName=PackageName FROM dbo.ServicePackagePurchases
 WHERE CustomerId=@acc AND Status='PAID' AND IsPlan=1 AND (ExpiresAt IS NULL OR ExpiresAt>@now) ORDER BY PaidAt DESC;
IF @unl=1 SET @kind='UNLIMITED';
ELSE
BEGIN
 SELECT TOP 1 @lot=Id FROM dbo.ServicePackagePurchases WITH (UPDLOCK,ROWLOCK)
  WHERE CustomerId=@acc AND Status='PAID' AND TransactionsRemaining>0 AND (ExpiresAt IS NULL OR ExpiresAt>@now)
  ORDER BY CASE WHEN ExpiresAt IS NULL THEN 1 ELSE 0 END, ExpiresAt, PaidAt;
 IF @lot IS NOT NULL BEGIN UPDATE dbo.ServicePackagePurchases SET TransactionsRemaining=TransactionsRemaining-1 WHERE Id=@lot; SET @kind='QUOTA'; END
 ELSE IF @planPrice IS NOT NULL BEGIN SET @kind='OVERAGE'; SET @price=@planPrice; END
 ELSE SET @kind='NO_QUOTA';
END
DECLARE @left int, @total int;
SELECT @left=ISNULL(SUM(TransactionsRemaining),0), @total=ISNULL(SUM(TransactionQuota),0) FROM dbo.ServicePackagePurchases
 WHERE CustomerId=@acc AND Status='PAID' AND (ExpiresAt IS NULL OR ExpiresAt>@now);
INSERT dbo.ServiceUsageEntries(CustomerId,PaymentTransactionId,PurchaseId,Kind,UnitPrice,RemainingAfter,Amount)
VALUES(@c,@tx,@lot,@kind,@price,CASE WHEN @kind='UNLIMITED' THEN NULL ELSE @left END,@amount);
COMMIT;
SELECT @kind,@left,@total,(SELECT TOP 1 Id FROM dbo.ServicePackagePurchases WHERE CustomerId=@acc AND Status='PAID' ORDER BY PaidAt DESC),@planPrice,@planName,@acc;
""", cn);
        cmd.Parameters.AddWithValue("@tx", transactionId);
        cmd.Parameters.AddWithValue("@c", customerId);
        cmd.Parameters.AddWithValue("@now", clock.GetUtcNow().UtcDateTime);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        // Alerts go to the owners of the service account.
        return new(r.GetGuid(6), r.GetString(0), r.GetInt32(1), r.GetInt32(2), r.IsDBNull(3) ? null : r.GetGuid(3),
            r.IsDBNull(4) ? null : r.GetDecimal(4), r.IsDBNull(5) ? null : r.GetString(5));
    }

    public async Task<bool> ClaimAlertAsync(Guid customerId, int threshold, Guid basisPurchaseId, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = new SqlCommand("""
IF EXISTS(SELECT 1 FROM dbo.ServiceUsageAlerts WHERE CustomerId=@c AND Threshold=@t AND BasisPurchaseId=@b) SELECT 0;
ELSE BEGIN INSERT dbo.ServiceUsageAlerts(CustomerId,Threshold,BasisPurchaseId) VALUES(@c,@t,@b); SELECT 1; END
""", cn);
        cmd.Parameters.AddWithValue("@c", customerId);
        cmd.Parameters.AddWithValue("@t", threshold);
        cmd.Parameters.AddWithValue("@b", basisPurchaseId);
        try { return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) == 1; }
        catch (SqlException ex) when (ex.Number is 2601 or 2627) { return false; }
    }

    public async Task<string> CustomerNameAsync(Guid customerId, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = new SqlCommand("SELECT Name FROM dbo.Customers WHERE Id=@c", cn);
        cmd.Parameters.AddWithValue("@c", customerId);
        return await cmd.ExecuteScalarAsync(ct) as string ?? "";
    }

    public async Task<IReadOnlyList<ServiceUsageOwner>> OwnersAsync(Guid customerId, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = new SqlCommand("""
SELECT u.DisplayName,u.Email,u.Phone FROM dbo.CustomerPortalMemberships m JOIN dbo.Users u ON u.Id=m.UserId
WHERE m.CustomerId=@c AND m.PortalRole='OWNER' AND m.IsActive=1 AND u.IsActive=1 AND u.IsDeleted=0
""", cn);
        cmd.Parameters.AddWithValue("@c", customerId);
        var list = new List<ServiceUsageOwner>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) list.Add(new(r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2)));
        return list;
    }

    public async Task<IReadOnlyList<ServiceUsageEntry>> EntriesAsync(Guid customerId, int take = 50, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        if (!await ReadyAsync(cn, ct)) return [];
        await using var cmd = new SqlCommand("""
SELECT TOP (@take) e.Id,e.CreatedAt,e.PaymentTransactionId,e.Kind,e.UnitPrice,e.RemainingAfter,e.Amount,
 COALESCE(t.VaAccountNumber,t.AccountNumber),o.OrderNo,p.PurchaseNo,t.TransactionAt,w.Name
FROM dbo.ServiceUsageEntries e
JOIN dbo.Customers w ON w.Id=e.CustomerId
JOIN dbo.PaymentTransactions t ON t.Id=e.PaymentTransactionId
LEFT JOIN dbo.CustomerOrders o ON o.Id=t.OrderId
LEFT JOIN dbo.ServicePackagePurchases p ON p.Id=e.PurchaseId
WHERE e.CustomerId IN (SELECT Id FROM dbo.Customers WHERE Id=@acc OR ServiceAccountId=@acc) ORDER BY e.Id DESC
""", cn);
        cmd.Parameters.AddWithValue("@take", take);
        cmd.Parameters.AddWithValue("@acc", await AccountAsync(cn, customerId, ct));
        var list = new List<ServiceUsageEntry>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            list.Add(new(r.GetInt64(0), Utc(r.GetDateTime(1)), r.GetInt64(2), r.GetString(3), r.GetDecimal(4), r.IsDBNull(5) ? null : r.GetInt32(5), r.GetDecimal(6),
                r.IsDBNull(7) ? null : r.GetString(7), r.IsDBNull(8) ? null : r.GetString(8), r.IsDBNull(9) ? null : r.GetString(9), r.IsDBNull(10) ? null : Utc(r.GetDateTime(10)), r.GetString(11)));
        return list;
    }

    public async Task<IReadOnlyList<ServiceUsageMonth>> MonthsAsync(Guid customerId, int months = 6, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        if (!await ReadyAsync(cn, ct)) return [];
        await using var cmd = new SqlCommand("""
SELECT TOP (@months) YEAR(x.L),MONTH(x.L),
 SUM(CASE WHEN x.Kind='QUOTA' THEN 1 ELSE 0 END),SUM(CASE WHEN x.Kind='OVERAGE' THEN 1 ELSE 0 END),
 SUM(CASE WHEN x.Kind='NO_QUOTA' THEN 1 ELSE 0 END),SUM(CASE WHEN x.Kind='UNLIMITED' THEN 1 ELSE 0 END),
 SUM(CASE WHEN x.Kind='OVERAGE' THEN x.UnitPrice ELSE 0 END)
FROM (SELECT DATEADD(hour,7,CreatedAt) AS L,Kind,UnitPrice FROM dbo.ServiceUsageEntries WHERE CustomerId IN (SELECT Id FROM dbo.Customers WHERE Id=@acc OR ServiceAccountId=@acc)) x
GROUP BY YEAR(x.L),MONTH(x.L) ORDER BY YEAR(x.L) DESC,MONTH(x.L) DESC
""", cn);
        cmd.Parameters.AddWithValue("@months", months);
        cmd.Parameters.AddWithValue("@acc", await AccountAsync(cn, customerId, ct));
        var list = new List<ServiceUsageMonth>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) list.Add(new(r.GetInt32(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3), r.GetInt32(4), r.GetInt32(5), r.GetDecimal(6)));
        return list;
    }

    private static DateTime Utc(DateTime d) => DateTime.SpecifyKind(d, DateTimeKind.Utc);

    /// <summary>The service account of a workspace (migration 097): the workspace holding the shared packages.</summary>
    internal static async Task<Guid> AccountAsync(SqlConnection cn, Guid customerId, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT COALESCE((SELECT ServiceAccountId FROM dbo.Customers WHERE Id=@c),@c)", cn);
        cmd.Parameters.AddWithValue("@c", customerId);
        return await cmd.ExecuteScalarAsync(ct) is Guid g ? g : customerId;
    }
}
