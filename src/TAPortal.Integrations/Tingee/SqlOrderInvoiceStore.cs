using TAPortal.Integrations;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace TAPortal.Integrations.Tingee;

/// <summary>dbo.CustomerInvoiceSettings and the invoice columns of dbo.CustomerOrders (migration 022). Every call is filtered by customer.</summary>
public sealed class SqlOrderInvoiceStore(IConfiguration configuration) : IOrderInvoiceStore
{
    private async Task<SqlConnection> Open(CancellationToken ct)
    {
        var cn = new SqlConnection(configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Configure Database__ConnectionString"));
        await cn.OpenAsync(ct);
        return cn;
    }

    private static SqlCommand Command(SqlConnection cn, SqlTransaction? tx, string sql, params (string Name, object? Value)[] args)
    {
        var cmd = new SqlCommand(sql, cn, tx);
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return cmd;
    }

    private static string? S(SqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);
    private static DateTime? D(SqlDataReader r, int i) => r.IsDBNull(i) ? null : DateTime.SpecifyKind(r.GetDateTime(i), DateTimeKind.Utc);

    public async Task<CustomerInvoiceSettings> SettingsAsync(Guid customerId, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, null, """
SELECT Provider,ProviderAccountId,ProviderTaxCode,ProviderUsername,InvoicePattern,InvoiceSeries,AutoIssueEnabled,SendEmail,AutoIssueFrom,ConnectedAt,
 IssueMode,HsmConfirmedAt,HsmConfirmedBy,ProviderSecret
FROM dbo.CustomerInvoiceSettings WHERE CustomerId=@c
""", ("@c", customerId));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct)
            ? new(customerId, r.GetString(0), r.IsDBNull(1) ? null : r.GetInt64(1), S(r, 2), S(r, 3), S(r, 4), S(r, 5), r.GetBoolean(6), r.GetBoolean(7), D(r, 8), D(r, 9),
                S(r, 10), D(r, 11), r.IsDBNull(12) ? null : r.GetGuid(12), r.IsDBNull(13) ? null : (byte[])r[13])
            : CustomerInvoiceSettings.Empty(customerId);
    }

    public async Task SaveSettingsAsync(CustomerInvoiceSettings s, Guid actor, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, null, """
UPDATE dbo.CustomerInvoiceSettings SET Provider=@p,ProviderAccountId=@acc,ProviderTaxCode=@tax,ProviderUsername=@user,InvoicePattern=@pattern,InvoiceSeries=@series,
 AutoIssueEnabled=@auto,SendEmail=@email,AutoIssueFrom=@from,ConnectedAt=@connected,IssueMode=@mode,HsmConfirmedAt=@hsmAt,HsmConfirmedBy=@hsmBy,
 ProviderSecret=@secret,UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@actor WHERE CustomerId=@c;
IF @@ROWCOUNT=0 INSERT dbo.CustomerInvoiceSettings(CustomerId,Provider,ProviderAccountId,ProviderTaxCode,ProviderUsername,InvoicePattern,InvoiceSeries,AutoIssueEnabled,SendEmail,AutoIssueFrom,ConnectedAt,
 IssueMode,HsmConfirmedAt,HsmConfirmedBy,ProviderSecret,UpdatedBy)
 VALUES(@c,@p,@acc,@tax,@user,@pattern,@series,@auto,@email,@from,@connected,@mode,@hsmAt,@hsmBy,@secret,@actor);
""", ("@c", s.CustomerId), ("@p", s.Provider), ("@acc", s.ProviderAccountId), ("@tax", s.ProviderTaxCode), ("@user", s.ProviderUsername), ("@pattern", s.InvoicePattern),
            ("@series", s.InvoiceSeries), ("@auto", s.AutoIssueEnabled), ("@email", s.SendEmail), ("@from", s.AutoIssueFrom), ("@connected", s.ConnectedAt),
            ("@mode", s.IssueMode), ("@hsmAt", s.HsmConfirmedAt), ("@hsmBy", s.HsmConfirmedBy), ("@actor", actor));
        // VARBINARY(MAX): AddWithValue would infer the size from the value; NULL needs the type stated.
        cmd.Parameters.Add(new SqlParameter("@secret", System.Data.SqlDbType.VarBinary, -1) { Value = (object?)s.ProviderSecret ?? DBNull.Value });
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<IReadOnlyList<(Guid CustomerId, Guid OrderId)>> DueAsync(int max, DateTime utcNow, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, null, """
SELECT TOP (@max) o.CustomerId,o.Id
FROM dbo.CustomerOrders o JOIN dbo.CustomerInvoiceSettings s ON s.CustomerId=o.CustomerId
WHERE o.Status='PAID' AND o.AutoIssueInvoice=1
  -- A preview draft made before the payment (operator 2026-12-29) does not stop the order's own invoice.
  AND (o.InvoiceStatus IN ('NONE','PENDING') OR o.InvoiceStatus='DRAFT' AND o.InvoiceBuyerCheck='PREVIEW')
  AND (s.ProviderAccountId IS NOT NULL OR s.ProviderSecret IS NOT NULL) AND s.InvoicePattern IS NOT NULL AND s.InvoiceSeries IS NOT NULL
  -- An order that chose how (InvoiceIssueMode, migration 082) is issued that way even when automatic issuing is off.
  AND (o.InvoiceIssueMode IS NOT NULL OR s.AutoIssueEnabled=1 AND s.AutoIssueFrom IS NOT NULL AND o.PaidAt>=s.AutoIssueFrom)
  AND (o.InvoiceNextAttemptAt IS NULL OR o.InvoiceNextAttemptAt<=@now) AND (o.InvoiceLockedUntil IS NULL OR o.InvoiceLockedUntil<@now)
ORDER BY o.PaidAt
""", ("@max", max), ("@now", utcNow));
        var list = new List<(Guid, Guid)>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) list.Add((r.GetGuid(0), r.GetGuid(1)));
        return list;
    }

    public async Task<OrderInvoiceJob?> ClaimAsync(Guid customerId, Guid orderId, DateTime utcNow, DateTime leaseUntil, bool manual, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        string orderNo;
        string? code;
        bool fromDraft, fromPreview;
        await using (var pick = Command(cn, tx, """
SELECT OrderNo,InvoiceCode,InvoiceStatus,InvoiceBuyerCheck FROM dbo.CustomerOrders WITH (UPDLOCK,ROWLOCK)
WHERE Id=@id AND CustomerId=@c AND Status='PAID'
  AND (InvoiceStatus IN ('NONE','PENDING') OR (@manual=1 AND InvoiceStatus IN ('FAILED','DRAFT')) OR (InvoiceStatus='DRAFT' AND InvoiceBuyerCheck='PREVIEW'))
  AND (InvoiceLockedUntil IS NULL OR InvoiceLockedUntil<@now)
""", ("@id", orderId), ("@c", customerId), ("@manual", manual), ("@now", utcNow)))
        await using (var r = await pick.ExecuteReaderAsync(ct))
        {
            if (!await r.ReadAsync(ct)) return null;
            orderNo = r.GetString(0);
            code = S(r, 1);
            fromDraft = r.GetString(2) == OrderInvoiceStatus.Draft;
            fromPreview = fromDraft && S(r, 3) == InvoiceBuyerChecks.Preview;
        }
        code ??= OrderInvoiceRules.InvoiceCode(orderNo, orderId);
        await using (var claim = Command(cn, tx, """
UPDATE dbo.CustomerOrders SET InvoiceStatus='PENDING',InvoiceCode=@code,InvoiceLockedUntil=@lease,
 InvoiceAttempts=CASE WHEN @manual=1 THEN 1 ELSE InvoiceAttempts+1 END,
 InvoiceBuyerCheck=NULLIF(InvoiceBuyerCheck,'PREVIEW'),UpdatedAt=SYSUTCDATETIME()
WHERE Id=@id AND CustomerId=@c
""", ("@id", orderId), ("@c", customerId), ("@code", code), ("@lease", leaseUntil), ("@manual", manual)))
            await claim.ExecuteNonQueryAsync(ct);
        var job = await ReadJobAsync(cn, tx, customerId, orderId, ct);
        await tx.CommitAsync(ct);
        return job with { FromDraft = fromDraft, FromPreview = fromPreview };
    }

    public async Task<OrderInvoiceJob?> PreviewClaimAsync(Guid customerId, Guid orderId, DateTime utcNow, DateTime leaseUntil, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        string orderNo;
        string? code;
        bool again;
        // A paid order set to issue by itself belongs to the worker: a draft there would be signed at once.
        await using (var pick = Command(cn, tx, """
SELECT OrderNo,InvoiceCode,InvoiceStatus FROM dbo.CustomerOrders WITH (UPDLOCK,ROWLOCK)
WHERE Id=@id AND CustomerId=@c
  AND (Status IN ('DRAFT','AWAITING_PAYMENT','PARTIALLY_PAID','EXPIRED') OR Status='PAID' AND AutoIssueInvoice=0)
  AND (InvoiceStatus IN ('NONE','FAILED') OR InvoiceStatus='DRAFT' AND InvoiceBuyerCheck='PREVIEW')
  AND (InvoiceLockedUntil IS NULL OR InvoiceLockedUntil<@now)
""", ("@id", orderId), ("@c", customerId), ("@now", utcNow)))
        await using (var r = await pick.ExecuteReaderAsync(ct))
        {
            if (!await r.ReadAsync(ct)) return null;
            orderNo = r.GetString(0);
            code = S(r, 1);
            again = r.GetString(2) == OrderInvoiceStatus.Draft;
        }
        await using (var claim = Command(cn, tx, "UPDATE dbo.CustomerOrders SET InvoiceCode=@code,InvoiceLockedUntil=@lease WHERE Id=@id AND CustomerId=@c",
            ("@id", orderId), ("@c", customerId), ("@code", code ?? OrderInvoiceRules.InvoiceCode(orderNo, orderId)), ("@lease", leaseUntil)))
            await claim.ExecuteNonQueryAsync(ct);
        var job = await ReadJobAsync(cn, tx, customerId, orderId, ct);
        await tx.CommitAsync(ct);
        return job with { FromDraft = again, FromPreview = again };
    }

    public Task PreviewSavedAsync(Guid customerId, Guid orderId, string invoiceCode, CancellationToken ct = default) => Execute(ct, """
-- PENDING: the money arrived while the draft was being made; the worker still issues the order from the preview state.
UPDATE dbo.CustomerOrders SET InvoiceStatus='DRAFT',InvoiceBuyerCheck='PREVIEW',InvoiceBuyerCheckAt=SYSUTCDATETIME(),InvoiceBuyerNote=NULL,
 InvoiceError=NULL,InvoiceNextAttemptAt=NULL,InvoiceLockedUntil=NULL,UpdatedAt=SYSUTCDATETIME()
WHERE Id=@id AND CustomerId=@c AND InvoiceCode=@code AND (InvoiceStatus IN ('NONE','FAILED','PENDING') OR InvoiceStatus='DRAFT' AND InvoiceBuyerCheck='PREVIEW')
""", ("@id", orderId), ("@c", customerId), ("@code", invoiceCode));

    public Task PreviewReleaseAsync(Guid customerId, Guid orderId, CancellationToken ct = default) =>
        Execute(ct, "UPDATE dbo.CustomerOrders SET InvoiceLockedUntil=NULL WHERE Id=@id AND CustomerId=@c", ("@id", orderId), ("@c", customerId));

    /// <summary>The claimed order's buyer and lines, inside the claim's transaction.</summary>
    private static async Task<OrderInvoiceJob> ReadJobAsync(SqlConnection cn, SqlTransaction tx, Guid customerId, Guid orderId, CancellationToken ct)
    {
        // The tax code and invoice name the payer corrected on the order's payment page (migration 024) replace the buyer
        // profile; a tax code given for a retail or unknown buyer makes the invoice a company invoice.
        OrderInvoiceJob job;
        await using (var read = Command(cn, tx, """
SELECT o.OrderNo,o.Description,o.InvoiceCode,o.InvoiceAttempts,m.MerchantId,
 CASE WHEN o.InvoiceBuyerTaxCode IS NOT NULL AND ISNULL(b.BuyerType,'INDIVIDUAL') NOT IN ('HOUSEHOLD','BUSINESS','ORGANIZATION') THEN 'BUSINESS' ELSE b.BuyerType END,
 COALESCE(o.InvoiceBuyerName,b.Name),COALESCE(o.InvoiceBuyerName,b.LegalName),COALESCE(o.InvoiceBuyerTaxCode,b.TaxCode),b.Address,b.Phone,b.Email,o.InvoiceIssueMode
FROM dbo.CustomerOrders o
LEFT JOIN dbo.CustomerBuyers b ON b.Id=o.ContactId AND b.CustomerId=o.CustomerId
OUTER APPLY (SELECT TOP 1 tm.MerchantId FROM dbo.TingeeMerchants tm WHERE tm.CustomerId=o.CustomerId ORDER BY tm.CreatedAt DESC) m
WHERE o.Id=@id AND o.CustomerId=@c
""", ("@id", orderId), ("@c", customerId)))
        await using (var r = await read.ExecuteReaderAsync(ct))
        {
            await r.ReadAsync(ct);
            job = new(customerId, orderId, r.GetString(0), S(r, 1), r.GetString(2), r.GetInt32(3), r.IsDBNull(4) ? null : r.GetInt64(4),
                S(r, 5), S(r, 6), S(r, 7), S(r, 8), S(r, 9), S(r, 10), S(r, 11), [], IssueMode: S(r, 12));
        }
        var lines = new List<OrderInvoiceLine>();
        await using (var linesCmd = Command(cn, tx, "SELECT LineNumber,ItemName,UnitName,Quantity,UnitPrice,TaxRateCode,AmountBeforeTax,TaxAmount FROM dbo.CustomerOrderLines WHERE OrderId=@id ORDER BY LineNumber", ("@id", orderId)))
        await using (var r = await linesCmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) lines.Add(new(r.GetInt32(0), r.GetString(1), S(r, 2), r.GetDecimal(3), r.GetDecimal(4), r.GetString(5),
                r.IsDBNull(6) ? null : r.GetDecimal(6), r.IsDBNull(7) ? null : r.GetDecimal(7)));
        return job with { Lines = lines };
    }

    public async Task CompleteAsync(Guid customerId, Guid orderId, OrderInvoiceIssued issued, string? note, CancellationToken ct = default)
    {
        await Execute(ct, """
UPDATE dbo.CustomerOrders SET InvoiceStatus='ISSUED',InvoiceNumber=ISNULL(@number,InvoiceNumber),InvoiceLookupCode=ISNULL(@lookup,InvoiceLookupCode),
 InvoiceTrackingCode=ISNULL(@tracking,InvoiceTrackingCode),InvoiceIssuedAt=ISNULL(InvoiceIssuedAt,SYSUTCDATETIME()),InvoiceError=@note,
 InvoiceLockedUntil=NULL,InvoiceNextAttemptAt=NULL,UpdatedAt=SYSUTCDATETIME()
WHERE Id=@id AND CustomerId=@c
""", ("@id", orderId), ("@c", customerId), ("@number", Cut(issued.InvoiceNumber, 40)), ("@lookup", Cut(issued.LookupCode, 60)), ("@tracking", Cut(issued.TrackingCode, 100)), ("@note", Cut(note, 500)));
        // Order history (operator 2026-12-02): every invoice outcome is kept on the order.
        await OrderEventLog.AddAsync(configuration["Database:ConnectionString"], new OrderEvent(customerId, orderId, OrderEventKinds.InvoiceIssued, Content: $"Số hóa đơn {issued.InvoiceNumber ?? "—"}" + (issued.LookupCode is { Length: > 0 } lc ? $" · mã tra cứu {lc}" : "") + (note is { Length: > 0 } ? " · " + note : ""), Ok: true), ct);
    }

    public async Task DraftAsync(Guid customerId, Guid orderId, string note, CancellationToken ct = default)
    {
        await Execute(ct, """
UPDATE dbo.CustomerOrders SET InvoiceStatus='DRAFT',InvoiceError=@note,InvoiceNextAttemptAt=NULL,InvoiceLockedUntil=NULL,UpdatedAt=SYSUTCDATETIME()
WHERE Id=@id AND CustomerId=@c AND InvoiceStatus='PENDING'
""", ("@id", orderId), ("@c", customerId), ("@note", Cut(note, 500)));
        // Order history (operator 2026-12-02): every invoice outcome is kept on the order.
        await OrderEventLog.AddAsync(configuration["Database:ConnectionString"], new OrderEvent(customerId, orderId, OrderEventKinds.InvoiceDraft, Content: "Hóa đơn nháp (chưa ký)" + (note is { Length: > 0 } ? " · " + note : ""), Ok: true), ct);
    }

    public async Task<bool> DraftRemovedAsync(Guid customerId, Guid orderId, string newInvoiceCode, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, null, """
UPDATE dbo.CustomerOrders SET InvoiceStatus='NONE',InvoiceCode=@code,InvoiceError=NULL,
  -- Removing a preview draft (operator 2026-12-29) keeps how the order is invoiced once paid.
  AutoIssueInvoice=CASE WHEN InvoiceBuyerCheck='PREVIEW' THEN AutoIssueInvoice ELSE 0 END,InvoiceIssueMode=CASE WHEN InvoiceBuyerCheck='PREVIEW' THEN InvoiceIssueMode END,
  InvoiceNextAttemptAt=NULL,InvoiceLockedUntil=NULL,InvoiceBuyerCheck=NULL,InvoiceBuyerCheckAt=NULL,UpdatedAt=SYSUTCDATETIME()
WHERE Id=@id AND CustomerId=@c AND InvoiceStatus='DRAFT'
""", ("@id", orderId), ("@c", customerId), ("@code", newInvoiceCode));
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }

    public async Task AwaitBuyerCheckAsync(Guid customerId, Guid orderId, CancellationToken ct = default)
    {
        // A new draft (e.g. made again after the buyer said the first was wrong) is announced again: the old send is forgotten.
        await Execute(ct, """
UPDATE dbo.CustomerOrders SET InvoiceBuyerCheck='WAITING',InvoiceBuyerCheckAt=SYSUTCDATETIME(),InvoiceBuyerNote=NULL
WHERE Id=@id AND CustomerId=@c AND InvoiceStatus='DRAFT';
IF @@ROWCOUNT=1 DELETE dbo.ZaloOaInvoiceDraftSends WHERE OrderId=@id;
""", ("@id", orderId), ("@c", customerId));
    }

    public async Task<bool> BuyerCheckAsync(Guid customerId, Guid orderId, bool confirmed, string? note, CancellationToken ct = default)
    {
        note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        await using var cn = await Open(ct);
        // Confirming is allowed after "chưa đúng" too (the buyer changed their mind); a second "chưa đúng" only replaces the note.
        await using var cmd = Command(cn, null, """
UPDATE dbo.CustomerOrders SET InvoiceBuyerCheck=@state,InvoiceBuyerCheckAt=SYSUTCDATETIME(),InvoiceBuyerNote=@note,UpdatedAt=SYSUTCDATETIME()
WHERE Id=@id AND CustomerId=@c AND InvoiceStatus='DRAFT' AND InvoiceBuyerCheck IN ('WAITING','DISPUTED')
""", ("@id", orderId), ("@c", customerId), ("@state", confirmed ? InvoiceBuyerChecks.Confirmed : InvoiceBuyerChecks.Disputed),
            ("@note", confirmed ? null : Cut(note, InvoiceBuyerChecks.NoteMax)));
        if (await cmd.ExecuteNonQueryAsync(ct) != 1) return false;
        await OrderEventLog.AddAsync(configuration["Database:ConnectionString"], new OrderEvent(customerId, orderId,
            confirmed ? OrderEventKinds.InvoiceBuyerConfirmed : OrderEventKinds.InvoiceBuyerDisputed, Actor: "Người mua",
            Content: confirmed ? "Người mua xác nhận hóa đơn nháp chính xác" : "Người mua báo hóa đơn nháp chưa đúng" + (note is null ? "" : ": " + Cut(note, InvoiceBuyerChecks.NoteMax))), ct);
        return true;
    }

    public async Task<IReadOnlyList<(Guid CustomerId, Guid OrderId)>> BuyerCheckOverdueAsync(DateTime beforeUtc, int max, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, null, """
SELECT TOP (@max) CustomerId,Id FROM dbo.CustomerOrders
WHERE InvoiceStatus='DRAFT' AND InvoiceBuyerCheck='WAITING' AND InvoiceBuyerCheckAt<@before
ORDER BY InvoiceBuyerCheckAt
""", ("@max", max), ("@before", beforeUtc));
        var list = new List<(Guid, Guid)>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) list.Add((r.GetGuid(0), r.GetGuid(1)));
        return list;
    }

    public async Task<bool> BuyerCheckExpiredAsync(Guid customerId, Guid orderId, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, null, """
UPDATE dbo.CustomerOrders SET InvoiceBuyerCheck='AUTO',InvoiceBuyerCheckAt=SYSUTCDATETIME(),UpdatedAt=SYSUTCDATETIME()
WHERE Id=@id AND CustomerId=@c AND InvoiceStatus='DRAFT' AND InvoiceBuyerCheck='WAITING'
""", ("@id", orderId), ("@c", customerId));
        if (await cmd.ExecuteNonQueryAsync(ct) != 1) return false;
        await OrderEventLog.AddAsync(configuration["Database:ConnectionString"], new OrderEvent(customerId, orderId, OrderEventKinds.InvoiceBuyerExpired,
            Actor: "Hệ thống", Content: $"Người mua chưa xác nhận hóa đơn nháp sau {InvoiceBuyerChecks.Deadline.TotalDays:0} ngày: tự động ký phát hành để đúng thời điểm lập hóa đơn"), ct);
        return true;
    }

    public async Task RetryLaterAsync(Guid customerId, Guid orderId, DateTime nextAttemptAt, string error, CancellationToken ct = default)
    {
        await Execute(ct, """
UPDATE dbo.CustomerOrders SET InvoiceStatus='PENDING',InvoiceError=@error,InvoiceNextAttemptAt=@next,InvoiceLockedUntil=NULL,UpdatedAt=SYSUTCDATETIME()
WHERE Id=@id AND CustomerId=@c AND InvoiceStatus='PENDING'
""", ("@id", orderId), ("@c", customerId), ("@error", Cut(error, 500)), ("@next", nextAttemptAt));
        // Order history (operator 2026-12-02): every invoice outcome is kept on the order.
        await OrderEventLog.AddAsync(configuration["Database:ConnectionString"], new OrderEvent(customerId, orderId, OrderEventKinds.InvoiceFailed, Content: $"Chưa xuất được, hệ thống tự thử lại lúc {nextAttemptAt.AddHours(7):HH:mm dd/MM/yyyy}: {error}", Ok: false), ct);
    }

    public async Task FailAsync(Guid customerId, Guid orderId, string error, CancellationToken ct = default)
    {
        await Execute(ct, """
UPDATE dbo.CustomerOrders SET InvoiceStatus='FAILED',InvoiceError=@error,InvoiceNextAttemptAt=NULL,InvoiceLockedUntil=NULL,UpdatedAt=SYSUTCDATETIME()
WHERE Id=@id AND CustomerId=@c AND InvoiceStatus='PENDING'
""", ("@id", orderId), ("@c", customerId), ("@error", Cut(error, 500)));
        // Order history (operator 2026-12-02): every invoice outcome is kept on the order.
        await OrderEventLog.AddAsync(configuration["Database:ConnectionString"], new OrderEvent(customerId, orderId, OrderEventKinds.InvoiceFailed, Content: error, Ok: false), ct);
    }

    public async Task MarkEmailedAsync(Guid customerId, Guid orderId, CancellationToken ct = default)
    {
        await Execute(ct, "UPDATE dbo.CustomerOrders SET InvoiceEmailedAt=SYSUTCDATETIME() WHERE Id=@id AND CustomerId=@c", ("@id", orderId), ("@c", customerId));
        // Order history (operator 2026-12-02): every invoice outcome is kept on the order.
        await OrderEventLog.AddAsync(configuration["Database:ConnectionString"], new OrderEvent(customerId, orderId, OrderEventKinds.InvoiceEmailed, Content: "Phần mềm hóa đơn gửi email hóa đơn cho người mua", Ok: true), ct);
    }

    public async Task<IReadOnlyList<SavedInvoiceTemplate>> SavedTemplatesAsync(Guid customerId, string provider, string environment, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, null, """
SELECT Id,Provider,Environment,InvoicePattern,InvoiceSeries,CreatedAt,IsDefault FROM dbo.CustomerInvoiceTemplates
WHERE CustomerId=@c AND Provider=@p AND Environment=@e ORDER BY CreatedAt,InvoiceSeries
""", ("@c", customerId), ("@p", provider), ("@e", environment));
        var list = new List<SavedInvoiceTemplate>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            list.Add(new(r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), DateTime.SpecifyKind(r.GetDateTime(5), DateTimeKind.Utc), r.GetBoolean(6)));
        return list;
    }

    public Task SaveTemplateAsync(Guid customerId, string provider, string environment, string pattern, string series, Guid actor, bool makeDefault = false, CancellationToken ct = default) => Execute(ct, """
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF NOT EXISTS (SELECT 1 FROM dbo.CustomerInvoiceTemplates WITH (UPDLOCK, HOLDLOCK) WHERE CustomerId=@c AND Provider=@p AND Environment=@e AND InvoicePattern=@pattern AND InvoiceSeries=@series)
 INSERT dbo.CustomerInvoiceTemplates(CustomerId,Provider,Environment,InvoicePattern,InvoiceSeries,CreatedBy) VALUES(@c,@p,@e,@pattern,@series,@actor);
IF @default=1
 UPDATE dbo.CustomerInvoiceTemplates SET IsDefault=CASE WHEN InvoicePattern=@pattern AND InvoiceSeries=@series THEN 1 ELSE 0 END WHERE CustomerId=@c AND Provider=@p AND Environment=@e;
COMMIT;
""", ("@c", customerId), ("@p", provider), ("@e", environment), ("@pattern", pattern), ("@series", series), ("@actor", actor), ("@default", makeDefault));

    public async Task<IReadOnlyList<InvoiceConnection>> ConnectionsAsync(Guid customerId, string provider, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, null, """
SELECT Provider,Environment,ProviderTaxCode,ProviderUsername,ProviderSecret,ConnectedAt FROM dbo.CustomerInvoiceConnections WHERE CustomerId=@c AND Provider=@p
""", ("@c", customerId), ("@p", provider));
        var list = new List<InvoiceConnection>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            list.Add(new(r.GetString(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3),
                r.IsDBNull(4) ? null : (byte[])r[4], r.IsDBNull(5) ? null : DateTime.SpecifyKind(r.GetDateTime(5), DateTimeKind.Utc)));
        return list;
    }

    public async Task SaveConnectionAsync(Guid customerId, InvoiceConnection x, Guid actor, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, null, """
SET XACT_ABORT ON;
BEGIN TRANSACTION;
UPDATE dbo.CustomerInvoiceConnections WITH (UPDLOCK, HOLDLOCK) SET ProviderTaxCode=@tax,ProviderUsername=@user,ProviderSecret=@secret,ConnectedAt=@at,UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@actor
WHERE CustomerId=@c AND Provider=@p AND Environment=@e;
IF @@ROWCOUNT=0
 INSERT dbo.CustomerInvoiceConnections(CustomerId,Provider,Environment,ProviderTaxCode,ProviderUsername,ProviderSecret,ConnectedAt,UpdatedBy) VALUES(@c,@p,@e,@tax,@user,@secret,@at,@actor);
COMMIT;
""", ("@c", customerId), ("@p", x.Provider), ("@e", x.Environment), ("@tax", x.ProviderTaxCode), ("@user", x.ProviderUsername), ("@at", x.ConnectedAt), ("@actor", actor));
        cmd.Parameters.Add(new SqlParameter("@secret", System.Data.SqlDbType.VarBinary, -1) { Value = (object?)x.ProviderSecret ?? DBNull.Value });
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public Task DeleteConnectionAsync(Guid customerId, string provider, string environment, CancellationToken ct = default) =>
        Execute(ct, "DELETE dbo.CustomerInvoiceConnections WHERE CustomerId=@c AND Provider=@p AND Environment=@e", ("@c", customerId), ("@p", provider), ("@e", environment));

    public Task DeleteTemplateAsync(Guid customerId, Guid templateId, CancellationToken ct = default) =>
        Execute(ct, "DELETE dbo.CustomerInvoiceTemplates WHERE Id=@id AND CustomerId=@c", ("@id", templateId), ("@c", customerId));

    public async Task<InvoiceSigningHealth> SigningHealthAsync(Guid customerId, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, null, """
SELECT MAX(CASE WHEN InvoiceStatus='ISSUED' THEN InvoiceIssuedAt END),
 MAX(CASE WHEN InvoiceStatus='DRAFT' AND InvoiceError LIKE @failed THEN UpdatedAt END)
FROM dbo.CustomerOrders WHERE CustomerId=@c AND InvoiceStatus IN ('ISSUED','DRAFT')
""", ("@c", customerId), ("@failed", OrderInvoiceRules.SigningFailedPrefix + "%"));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new(D(r, 0), D(r, 1)) : InvoiceSigningHealth.None;
    }

    private async Task Execute(CancellationToken ct, string sql, params (string Name, object? Value)[] args)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, null, sql, args);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static string? Cut(string? text, int max) => text is null || text.Length <= max ? text : text[..max];
}

/// <summary>Issues automatic invoices of paid orders in the webhook site, shortly after the payment that completed them.</summary>
public sealed class OrderInvoiceWorker(IServiceScopeFactory scopes, ILogger<OrderInvoiceWorker> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("ORDER_INVOICE_WORKER_STARTED interval={Interval}", Interval);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<OrderInvoicer>().RunOnceAsync(ct: stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "ORDER_INVOICE_WORKER_ERROR"); }
            try { await Task.Delay(Interval, stoppingToken); } catch (OperationCanceledException) { break; }
        }
    }
}
