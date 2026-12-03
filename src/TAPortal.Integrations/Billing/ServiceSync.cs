using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace TAPortal.Integrations.Billing;

// SERVICE-PACKAGES phase 3 (operator 2026-12-03): a company whose sync is stopped keeps receiving money (its buyers still
// scan the QR and pay), but the system does not apply those payments: the payment webhooks stay HELD in the inbox. Sync
// stops when the company is not unlimited, has no transaction left in a paid unexpired lot and its current plan has no
// overage price (Cơ bản, or no plan), or (phase 4) when its overage debt is overdue. After buying, an owner or admin
// releases the held payments: (a) applied without issuing invoices automatically, or (b) applied as usual (invoices issued
// for orders paid in full when the company turned automatic invoices on).

public sealed record ServiceSyncState(bool Blocked, string? Reason, int Held, DateTime? OldestHeldUtc)
{
    public static readonly ServiceSyncState Open = new(false, null, 0, null);
}

public static class ServiceSyncReason
{
    public const string NoQuota = "NO_QUOTA", Overdue = "OVERDUE";

    public static string Text(string? reason) => reason switch
    {
        Overdue => "phí vượt gói quá hạn 30 ngày chưa thanh toán",
        _ => "đã hết lượt giao dịch trong gói"
    };
}

public interface IServiceSyncStore
{
    Task<ServiceSyncState> StateAsync(Guid customerId, CancellationToken ct = default);

    /// <summary>Releases the held payments of a company whose sync is open again; returns how many (0 while still stopped).</summary>
    Task<int> ReleaseAsync(Guid customerId, bool autoInvoice, CancellationToken ct = default);
}

public static class ServiceSyncSql
{
    /// <summary>
    /// T-SQL expression: 'NO_QUOTA' / 'OVERDUE' when the sync of workspace @sc is stopped, else NULL; decided on its service account (migration 097). Needs migrations 089, 090
    /// and 096 (dbo.ServiceOverageBills of phase 4 is used only when it exists).
    /// </summary>
    public const string BlockReason = """
(SELECT CASE
  WHEN ISNULL(c.UnlimitedTransactions,0)=1 THEN NULL
  WHEN OBJECT_ID(N'dbo.ServiceOverageBills',N'U') IS NOT NULL AND EXISTS(SELECT 1 FROM dbo.ServiceOverageBills ob WHERE ob.CustomerId=c.Id AND ob.Status='ISSUED' AND ob.DueAt<DATEADD(day,-30,SYSUTCDATETIME())) THEN 'OVERDUE'
  WHEN EXISTS(SELECT 1 FROM dbo.ServicePackagePurchases p WHERE p.CustomerId=c.Id AND p.Status='PAID' AND p.TransactionsRemaining>0 AND (p.ExpiresAt IS NULL OR p.ExpiresAt>SYSUTCDATETIME())) THEN NULL
  WHEN EXISTS(SELECT 1 FROM dbo.ServicePackagePurchases p WHERE p.CustomerId=c.Id AND p.Status='PAID' AND p.IsPlan=1 AND p.OverageUnitPrice IS NOT NULL AND (p.ExpiresAt IS NULL OR p.ExpiresAt>SYSUTCDATETIME())) THEN NULL
  ELSE 'NO_QUOTA' END
 FROM dbo.Customers c WHERE c.Id=COALESCE((SELECT a.ServiceAccountId FROM dbo.Customers a WHERE a.Id=@sc),@sc))
""";
}

public sealed class SqlServiceSyncStore(IConfiguration configuration) : IServiceSyncStore
{
    private async Task<SqlConnection> Open(CancellationToken ct)
    {
        var cn = new SqlConnection(configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Configure Database__ConnectionString"));
        await cn.OpenAsync(ct);
        return cn;
    }

    public async Task<ServiceSyncState> StateAsync(Guid customerId, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = new SqlCommand($"""
IF COL_LENGTH(N'dbo.TingeeWebhookInbox',N'HeldCustomerId') IS NULL OR COL_LENGTH(N'dbo.Customers',N'UnlimitedTransactions') IS NULL BEGIN SELECT NULL,0,NULL; RETURN; END
EXEC sp_executesql N'SELECT {ServiceSyncSql.BlockReason.Replace("'", "''")},
 (SELECT COUNT(*) FROM dbo.TingeeWebhookInbox WHERE Status=''HELD'' AND HeldCustomerId=@sc),
 (SELECT MIN(ReceivedAt) FROM dbo.TingeeWebhookInbox WHERE Status=''HELD'' AND HeldCustomerId=@sc)', N'@sc uniqueidentifier', @sc=@c;
""", cn);
        cmd.Parameters.AddWithValue("@c", customerId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return ServiceSyncState.Open;
        var reason = r.IsDBNull(0) ? null : r.GetString(0);
        return new(reason is not null, reason, r.GetInt32(1), r.IsDBNull(2) ? null : DateTime.SpecifyKind(r.GetDateTime(2), DateTimeKind.Utc));
    }

    public async Task<int> ReleaseAsync(Guid customerId, bool autoInvoice, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = new SqlCommand($"""
SET XACT_ABORT ON;
BEGIN TRAN;
DECLARE @reason varchar(20) = {ServiceSyncSql.BlockReason};
IF @reason IS NOT NULL BEGIN ROLLBACK; SELECT 0; RETURN; END
UPDATE dbo.TingeeWebhookInbox SET Status='RECEIVED',NoAutoInvoice=CASE WHEN @auto=1 THEN 0 ELSE 1 END,Attempts=0,
 LastError=CASE WHEN @auto=1 THEN N'Đồng bộ lại: xuất hóa đơn tự động' ELSE N'Đồng bộ lại: xuất hóa đơn tay' END
WHERE Status='HELD' AND HeldCustomerId=@sc;
DECLARE @n int = @@ROWCOUNT;
COMMIT;
SELECT @n;
""", cn);
        cmd.Parameters.AddWithValue("@sc", customerId);
        cmd.Parameters.AddWithValue("@auto", autoInvoice);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }
}
