using System.Globalization;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace TAPortal.Shared;

// SERVICE-PACKAGES phase 4 (operator 2026-12-03): overage debt. After each month (Vietnam time) the overage entries of the
// usage ledger become one bill (phiếu thu) per company; T.A confirms the payment (and records its e-invoice number). Buying
// a package only adds transactions: it never pays a bill. A bill unpaid 30 days after it was issued stops the company's sync
// (TAPortal.Integrations.Tingee.ServiceSyncSql) until it is paid; the company's pages show the debt and the days left.

public static class ServiceBillStatus
{
    public const string Issued = "ISSUED", Paid = "PAID", Cancelled = "CANCELLED";
    public static readonly IReadOnlyList<string> All = [Issued, Paid, Cancelled];

    public static (string Label, string Tone) Display(string status, bool overdue) => status switch
    {
        Issued when overdue => ("Quá hạn", "danger"),
        Issued => ("Chờ thanh toán", "warning"),
        Paid => ("Đã thanh toán", "success"),
        Cancelled => ("Đã hủy", "neutral"),
        _ => (status, "neutral")
    };
}

public sealed record ServiceOverageBill(Guid Id, string BillNo, Guid CustomerId, string CustomerCode, string CustomerName, int Year, int Month, int Quantity,
    decimal Amount, string Status, DateTime IssuedAtUtc, DateTime DueAtUtc, DateTime? PaidAtUtc, decimal? PaidAmount, string? PaymentMethod,
    string? PaymentReference, string? InvoiceNo, string? CancelReason)
{
    public string Period => $"{Month:00}/{Year}";
    public bool IsOverdue(DateTime nowUtc) => Status == ServiceBillStatus.Issued && ServiceBillingRules.StopsAtUtc(DueAtUtc) <= nowUtc;
}

/// <summary>Unpaid bills of a company: their total, the oldest due date and when its sync stops for them.</summary>
public sealed record ServiceDebt(decimal Amount, int Bills, DateTime? OldestDueUtc)
{
    public static readonly ServiceDebt None = new(0, 0, null);
    public DateTime? StopsAtUtc => OldestDueUtc is DateTime d ? ServiceBillingRules.StopsAtUtc(d) : null;

    /// <summary>Whole days left before the sync stops (0 when it has stopped); null without debt.</summary>
    public int? DaysLeft(DateTime nowUtc) => StopsAtUtc is DateTime s ? Math.Max(0, (int)Math.Ceiling((s - nowUtc).TotalDays)) : null;
}

public sealed class ServiceBillConfirmInput
{
    public decimal PaidAmount { get; set; }
    public string Method { get; set; } = "BANK_TRANSFER";
    public string? Reference { get; set; }
    public string? InvoiceNo { get; set; }
}

public enum ServiceBillOutcome { Done, NotFound, NotIssued, AuditUnavailable }

public static class ServiceBillingRules
{
    /// <summary>Operator: debt unpaid for more than 30 days stops the sync.</summary>
    public const int GraceDays = 30;

    public static DateTime StopsAtUtc(DateTime dueUtc) => dueUtc.AddDays(GraceDays);

    /// <summary>The start of the Vietnam month containing <paramref name="nowUtc"/>, in UTC: entries before it can be billed.</summary>
    public static DateTime MonthStartUtc(DateTime nowUtc)
    {
        var local = nowUtc.AddHours(7);
        return new DateTime(local.Year, local.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddHours(-7);
    }

    /// <summary>PT-202612-KH0001 (at most 30 characters).</summary>
    public static string BillNo(int year, int month, string customerCode)
    {
        var no = $"PT-{year:0000}{month:00}-{customerCode}";
        return no.Length <= 30 ? no : no[..30];
    }

    public static string NoticeSubject(ServiceOverageBill b) => $"Hóa đơn tự động - Phiếu thu phí vượt gói tháng {b.Period}";

    public static string NoticeText(ServiceOverageBill b) =>
        $"Phiếu thu {b.BillNo}: phí vượt gói tháng {b.Period} của {b.CustomerName} là {ServicePackageRules.Money(b.Amount)} " +
        $"({b.Quantity.ToString("#,##0", CultureInfo.GetCultureInfo("vi-VN"))} giao dịch).\n" +
        $"Vui lòng thanh toán trước {ServicePackageRules.Local(StopsAtUtc(b.DueAtUtc), "dd/MM/yyyy")}; quá hạn này hệ thống tạm dừng đồng bộ giao dịch tiền về cho tới khi thanh toán. " +
        "Mua thêm gói chỉ cộng thêm lượt giao dịch, không trừ vào phiếu thu.\nXem chi tiết ở mục Gói dịch vụ trên Hóa đơn tự động.\n\nhoadontudong.vn - 1 sản phẩm của Tư vấn giải pháp T.A";
}

public interface IServiceBillingStore
{
    /// <summary>Bills the overage entries of past months not billed yet; returns the bills created or extended.</summary>
    Task<IReadOnlyList<ServiceOverageBill>> IssueDueAsync(DateTime nowUtc, CancellationToken ct = default);
    Task<IReadOnlyList<ServiceOverageBill>> BillsAsync(Guid? customerId, string? status, int take = 200, CancellationToken ct = default);
    Task<ServiceOverageBill?> BillAsync(Guid id, Guid? customerId = null, CancellationToken ct = default);
    Task<ServiceDebt> DebtAsync(Guid customerId, CancellationToken ct = default);
    Task<ServiceBillOutcome> ConfirmPaidAsync(Guid id, ServiceBillConfirmInput input, Guid actor, CancellationToken ct = default);
    Task<ServiceBillOutcome> CancelAsync(Guid id, string? reason, Guid actor, CancellationToken ct = default);
}

public sealed class SqlServiceBillingStore(IConfiguration configuration) : IServiceBillingStore
{
    private bool RequireAudit => AuditPolicy.RequireDurable(configuration);

    private async Task<SqlConnection> Open(CancellationToken ct)
    {
        var cn = new SqlConnection(configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Configure Database__ConnectionString"));
        await cn.OpenAsync(ct);
        return cn;
    }

    private static async Task<bool> ReadyAsync(SqlConnection cn, CancellationToken ct, SqlTransaction? tx = null)
    {
        await using var cmd = new SqlCommand("SELECT CASE WHEN OBJECT_ID(N'dbo.ServiceOverageBills',N'U') IS NULL THEN 0 ELSE 1 END", cn, tx);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) == 1;
    }

    private const string Select = """
SELECT b.Id,b.BillNo,b.CustomerId,c.Code,c.Name,b.PeriodYear,b.PeriodMonth,b.Quantity,b.Amount,b.Status,b.IssuedAt,b.DueAt,b.PaidAt,b.PaidAmount,
 b.PaymentMethod,b.PaymentReference,b.InvoiceNo,b.CancelReason
FROM dbo.ServiceOverageBills b JOIN dbo.Customers c ON c.Id=b.CustomerId
""";

    private static ServiceOverageBill Read(SqlDataReader r)
    {
        static DateTime U(DateTime d) => DateTime.SpecifyKind(d, DateTimeKind.Utc);
        return new(r.GetGuid(0), r.GetString(1), r.GetGuid(2), r.GetString(3), r.GetString(4), r.GetInt32(5), r.GetInt32(6), r.GetInt32(7), r.GetDecimal(8),
            r.GetString(9), U(r.GetDateTime(10)), U(r.GetDateTime(11)), r.IsDBNull(12) ? null : U(r.GetDateTime(12)), r.IsDBNull(13) ? null : r.GetDecimal(13),
            r.IsDBNull(14) ? null : r.GetString(14), r.IsDBNull(15) ? null : r.GetString(15), r.IsDBNull(16) ? null : r.GetString(16), r.IsDBNull(17) ? null : r.GetString(17));
    }

    public async Task<IReadOnlyList<ServiceOverageBill>> IssueDueAsync(DateTime nowUtc, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        if (!await ReadyAsync(cn, ct)) return [];
        var groups = new List<(Guid Customer, string Code, int Year, int Month)>();
        await using (var cmd = new SqlCommand("""
SELECT a.Id,a.Code,YEAR(DATEADD(hour,7,e.CreatedAt)),MONTH(DATEADD(hour,7,e.CreatedAt))
FROM dbo.ServiceUsageEntries e JOIN dbo.Customers w ON w.Id=e.CustomerId JOIN dbo.Customers a ON a.Id=COALESCE(w.ServiceAccountId,w.Id)
WHERE e.Kind='OVERAGE' AND e.BillId IS NULL AND e.CreatedAt<@start
GROUP BY a.Id,a.Code,YEAR(DATEADD(hour,7,e.CreatedAt)),MONTH(DATEADD(hour,7,e.CreatedAt))
""", cn))
        {
            cmd.Parameters.AddWithValue("@start", ServiceBillingRules.MonthStartUtc(nowUtc));
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) groups.Add((r.GetGuid(0), r.GetString(1), r.GetInt32(2), r.GetInt32(3)));
        }
        var issued = new List<ServiceOverageBill>();
        foreach (var g in groups)
        {
            // One transaction per company and month: the bill is created (or an issued one extended) and its entries linked to it.
            await using var cmd = new SqlCommand("""
SET XACT_ABORT ON;
BEGIN TRAN;
DECLARE @id uniqueidentifier, @status varchar(20);
SELECT @id=Id,@status=Status FROM dbo.ServiceOverageBills WITH (UPDLOCK,HOLDLOCK) WHERE CustomerId=@c AND PeriodYear=@y AND PeriodMonth=@m;
IF @id IS NOT NULL AND @status<>'ISSUED' BEGIN ROLLBACK; RETURN; END
IF @id IS NULL
BEGIN
 SET @id=NEWID();
 INSERT dbo.ServiceOverageBills(Id,BillNo,CustomerId,PeriodYear,PeriodMonth,Quantity,Amount,DueAt) VALUES(@id,@no,@c,@y,@m,0,0,SYSUTCDATETIME());
END
UPDATE dbo.ServiceUsageEntries SET BillId=@id
WHERE CustomerId IN (SELECT Id FROM dbo.Customers WHERE Id=@c OR ServiceAccountId=@c) AND Kind='OVERAGE' AND BillId IS NULL AND YEAR(DATEADD(hour,7,CreatedAt))=@y AND MONTH(DATEADD(hour,7,CreatedAt))=@m AND CreatedAt<@start;
UPDATE b SET Quantity=x.n,Amount=x.a FROM dbo.ServiceOverageBills b
 CROSS APPLY (SELECT COUNT(*) n,ISNULL(SUM(UnitPrice),0) a FROM dbo.ServiceUsageEntries WHERE BillId=@id) x WHERE b.Id=@id;
COMMIT;
SELECT @id;
""", cn);
            cmd.Parameters.AddWithValue("@c", g.Customer);
            cmd.Parameters.AddWithValue("@y", g.Year);
            cmd.Parameters.AddWithValue("@m", g.Month);
            cmd.Parameters.AddWithValue("@no", ServiceBillingRules.BillNo(g.Year, g.Month, g.Code));
            cmd.Parameters.AddWithValue("@start", ServiceBillingRules.MonthStartUtc(nowUtc));
            if (await cmd.ExecuteScalarAsync(ct) is Guid id && await BillAsync(id, null, ct) is { } bill) issued.Add(bill);
        }
        return issued;
    }

    public async Task<IReadOnlyList<ServiceOverageBill>> BillsAsync(Guid? customerId, string? status, int take = 200, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        if (!await ReadyAsync(cn, ct)) return [];
        await using var cmd = new SqlCommand($"SELECT TOP (@take) * FROM ({Select} WHERE (@c IS NULL OR b.CustomerId=@c) AND (@s IS NULL OR b.Status=@s)) x ORDER BY x.PeriodYear DESC,x.PeriodMonth DESC,x.Code", cn);
        cmd.Parameters.AddWithValue("@take", take);
        cmd.Parameters.AddWithValue("@c", customerId is Guid w ? await SqlServiceUsageStore.AccountAsync(cn, w, ct) : DBNull.Value);
        cmd.Parameters.AddWithValue("@s", (object?)status ?? DBNull.Value);
        var list = new List<ServiceOverageBill>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) list.Add(Read(r));
        return list;
    }

    public async Task<ServiceOverageBill?> BillAsync(Guid id, Guid? customerId = null, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        if (!await ReadyAsync(cn, ct)) return null;
        await using var cmd = new SqlCommand(Select + " WHERE b.Id=@id AND (@c IS NULL OR b.CustomerId=@c)", cn);
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@c", (object?)customerId ?? DBNull.Value);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? Read(r) : null;
    }

    public async Task<ServiceDebt> DebtAsync(Guid customerId, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        if (!await ReadyAsync(cn, ct)) return ServiceDebt.None;
        await using var cmd = new SqlCommand("SELECT ISNULL(SUM(Amount),0),COUNT(*),MIN(DueAt) FROM dbo.ServiceOverageBills WHERE CustomerId=@c AND Status='ISSUED'", cn);
        cmd.Parameters.AddWithValue("@c", await SqlServiceUsageStore.AccountAsync(cn, customerId, ct));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        await r.ReadAsync(ct);
        return new(r.GetDecimal(0), r.GetInt32(1), r.IsDBNull(2) ? null : DateTime.SpecifyKind(r.GetDateTime(2), DateTimeKind.Utc));
    }

    public async Task<ServiceBillOutcome> ConfirmPaidAsync(Guid id, ServiceBillConfirmInput input, Guid actor, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        await using (var cmd = new SqlCommand("""
UPDATE dbo.ServiceOverageBills SET Status='PAID',PaidAt=SYSUTCDATETIME(),PaidAmount=@paid,PaymentMethod=@method,PaymentReference=@ref,InvoiceNo=@inv,ConfirmedBy=@a
WHERE Id=@id AND Status='ISSUED';
SELECT @@ROWCOUNT;
""", cn, tx))
        {
            cmd.Parameters.AddWithValue("@id", id);
            cmd.Parameters.AddWithValue("@paid", input.PaidAmount);
            cmd.Parameters.AddWithValue("@method", input.Method);
            cmd.Parameters.AddWithValue("@ref", (object?)Trim(input.Reference, 100) ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@inv", (object?)Trim(input.InvoiceNo, 50) ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@a", actor);
            if (Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) == 0) { await tx.RollbackAsync(ct); return await ExistsAsync(id, ct) ? ServiceBillOutcome.NotIssued : ServiceBillOutcome.NotFound; }
        }
        try
        {
            await AuditSql.WriteOrThrowAsync(cn, tx, RequireAudit, actor, "SERVICE_BILL_PAID", "dbo.ServiceOverageBills", id.ToString(), "{}",
                AuditSql.Json(("paidAmount", input.PaidAmount), ("method", input.Method), ("invoiceNo", Trim(input.InvoiceNo, 50))), null);
        }
        catch (AuditUnavailableException) { await tx.RollbackAsync(ct); return ServiceBillOutcome.AuditUnavailable; }
        await tx.CommitAsync(ct);
        return ServiceBillOutcome.Done;
    }

    public async Task<ServiceBillOutcome> CancelAsync(Guid id, string? reason, Guid actor, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        await using (var cmd = new SqlCommand("""
UPDATE dbo.ServiceOverageBills SET Status='CANCELLED',CancelledAt=SYSUTCDATETIME(),CancelledBy=@a,CancelReason=@r WHERE Id=@id AND Status='ISSUED';
SELECT @@ROWCOUNT;
""", cn, tx))
        {
            cmd.Parameters.AddWithValue("@id", id);
            cmd.Parameters.AddWithValue("@a", actor);
            cmd.Parameters.AddWithValue("@r", (object?)Trim(reason, 300) ?? DBNull.Value);
            if (Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) == 0) { await tx.RollbackAsync(ct); return await ExistsAsync(id, ct) ? ServiceBillOutcome.NotIssued : ServiceBillOutcome.NotFound; }
        }
        try
        {
            await AuditSql.WriteOrThrowAsync(cn, tx, RequireAudit, actor, "SERVICE_BILL_CANCELLED", "dbo.ServiceOverageBills", id.ToString(), "{}",
                AuditSql.Json(("reason", Trim(reason, 300))), null);
        }
        catch (AuditUnavailableException) { await tx.RollbackAsync(ct); return ServiceBillOutcome.AuditUnavailable; }
        await tx.CommitAsync(ct);
        return ServiceBillOutcome.Done;
    }

    private async Task<bool> ExistsAsync(Guid id, CancellationToken ct) => await BillAsync(id, null, ct) is not null;

    private static string? Trim(string? v, int max) => string.IsNullOrWhiteSpace(v) ? null : v.Trim().Length <= max ? v.Trim() : v.Trim()[..max];
}
