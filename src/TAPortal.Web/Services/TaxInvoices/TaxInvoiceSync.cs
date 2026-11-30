using System.Diagnostics;
using Microsoft.Extensions.Caching.Memory;

namespace TAPortal.Web.Services.TaxInvoices;

public sealed record TaxInvoiceSyncResult(bool Ok, string Status, int Received, int Inserted, int Updated, int XmlSaved, int XmlFailed, int XmlRemaining, string Message);

public sealed record TaxPortalLoginResult(bool Ok, string Message);

// Orchestrates one staff member's work on one customer: log in (CAPTCHA typed by the staff member), list invoices month
// by month and page by page, store them, then fetch the missing XML files within a time budget. The GDT session token is
// kept in memory only, per (staff member, customer), for at most SessionMinutes; it is never written anywhere.
public sealed class TaxInvoiceSync(IGdtInvoicePortal portal, ITaxInvoiceStore store, ICustomerSecretProtector secrets, IMemoryCache cache, ILogger<TaxInvoiceSync> logger)
{
    public const int SessionMinutes = 30;
    public const int MaxPagesPerMonth = 200;          // 10 000 invoices a month per direction
    public const int XmlPerRequest = 80;
    public static readonly TimeSpan XmlBudget = TimeSpan.FromSeconds(75);

    private sealed record Session(string Token, DateTime ExpiresAt);

    private static string CacheKey(Guid actor, Guid customerId) => $"taxinvoice-session:{actor:N}:{customerId:N}";

    public DateTime? SessionExpiresAt(Guid actor, Guid customerId) =>
        cache.TryGetValue<Session>(CacheKey(actor, customerId), out var s) && s!.ExpiresAt > DateTime.UtcNow ? s.ExpiresAt : null;

    public void EndSession(Guid actor, Guid customerId) => cache.Remove(CacheKey(actor, customerId));

    public Task<GdtCaptcha> CaptchaAsync(CancellationToken ct = default) => portal.GetCaptchaAsync(ct);

    public async Task<TaxPortalLoginResult> LoginAsync(Guid customerId, Guid actor, string? ip, string captchaKey, string captchaValue, CancellationToken ct = default)
    {
        if (!secrets.Enabled) return new(false, "Máy chủ chưa cấu hình khóa giải mã mật khẩu khách hàng (CustomerSecrets__Key).");
        var secret = await store.ReadLoginSecretAsync(customerId, actor, ip);
        switch (secret.Outcome)
        {
            case TaxPortalLoginOutcome.NoAccount: return new(false, "Khách hàng chưa có tài khoản \"Hóa đơn điện tử (hoadondientu.gdt.gov.vn)\" trong tab Tài khoản hệ thống.");
            case TaxPortalLoginOutcome.NoPassword: return new(false, "Tài khoản hoadondientu.gdt.gov.vn của khách hàng chưa có tên đăng nhập hoặc mật khẩu.");
            case TaxPortalLoginOutcome.AuditUnavailable: return new(false, "Không ghi được nhật ký audit (dbo.AuditLogs) nên không dùng mật khẩu của khách hàng.");
        }
        var password = secrets.Unprotect(secret.PasswordCipher!, CustomerSecretContext.For(customerId, secret.AccountId, SecretField.Password));
        if (password is null)
        {
            logger.LogError("TAX_INVOICE_SECRET_UNREADABLE customer={CustomerId} account={AccountId}", customerId, secret.AccountId);
            return new(false, "Không giải mã được mật khẩu: khóa CustomerSecrets__Key trên máy chủ không khớp với khóa đã dùng khi lưu. Nhập lại mật khẩu ở tab Tài khoản hệ thống.");
        }
        try
        {
            var token = await portal.LoginAsync(secret.Username!.Trim(), password, captchaKey, captchaValue.Trim(), ct);
            var session = new Session(token, DateTime.UtcNow.AddMinutes(SessionMinutes));
            cache.Set(CacheKey(actor, customerId), session, session.ExpiresAt);
            logger.LogInformation("Tax portal session opened. Actor {ActorId}, customer {CustomerId}.", actor, customerId);
            return new(true, "Đã đăng nhập cổng hóa đơn điện tử.");
        }
        catch (GdtPortalException ex)
        {
            logger.LogWarning("Tax portal login failed for customer {CustomerId}: {Kind}", customerId, ex.Kind);
            return new(false, ex.Message);
        }
    }

    public async Task<TaxInvoiceSyncResult> SyncAsync(Guid customerId, Guid actor, DateOnly from, DateOnly to, IReadOnlyList<GdtInvoiceDirection> directions, bool downloadXml, CancellationToken ct = default)
    {
        if (!cache.TryGetValue<Session>(CacheKey(actor, customerId), out var session) || session!.ExpiresAt <= DateTime.UtcNow)
            return new(false, "FAILED", 0, 0, 0, 0, 0, 0, "Chưa đăng nhập cổng thuế hoặc phiên đã hết hạn. Nhập captcha để đăng nhập.");
        var codes = string.Join(",", directions.Select(TaxInvoiceDirections.Code));
        var syncId = await store.StartSyncAsync(customerId, from, to, codes, actor);
        int received = 0, inserted = 0, updated = 0;
        string? listError = null;
        try
        {
            foreach (var direction in directions)
            foreach (var (monthFrom, monthTo) in TaxInvoicePeriods.Months(from, to))
            {
                string? state = null;
                var seen = new HashSet<string>(StringComparer.Ordinal);
                for (var page = 0; page < MaxPagesPerMonth; page++)
                {
                    var result = await portal.ListAsync(session.Token, direction, monthFrom, monthTo, state, ct);
                    var records = result.Items.Select(i => GdtInvoiceMapper.FromListItem(i, direction)).OfType<TaxInvoiceRecord>().ToList();
                    received += records.Count;
                    if (records.Count > 0)
                    {
                        var saved = await store.UpsertAsync(customerId, records);
                        inserted += saved.Inserted; updated += saved.Updated;
                    }
                    state = result.State;
                    if (state is null || result.Items.Count == 0) break;
                    if (!seen.Add(state)) throw new GdtPortalException(GdtFailure.BadResponse, "Cổng thuế trả lại trang đã đọc; danh sách có thể chưa đầy đủ.");
                }
            }
        }
        catch (GdtPortalException ex)
        {
            if (ex.Kind == GdtFailure.SessionExpired) EndSession(actor, customerId);
            listError = ex.Message;
        }

        var xml = downloadXml && listError is null ? await DownloadXmlCore(customerId, actor, session.Token, from, to, ct) : (Saved: 0, Failed: 0, Remaining: 0, Error: (string?)null);
        var error = listError ?? xml.Error;
        var status = listError is not null ? (received > 0 ? "PARTIAL" : "FAILED") : xml.Error is not null || xml.Remaining > 0 ? "PARTIAL" : "SUCCEEDED";
        var message = $"Nhận {received} hóa đơn ({inserted} mới, {updated} cập nhật)"
            + (downloadXml ? $"; tải {xml.Saved} XML" + (xml.Failed > 0 ? $", {xml.Failed} hóa đơn không có XML" : "") + (xml.Remaining > 0 ? $", còn {xml.Remaining}+ XML chưa tải (bấm \"Tải XML còn thiếu\")" : "") : "")
            + "." + (error is null ? "" : " Lỗi: " + error);
        await store.FinishSyncAsync(syncId, status, received, inserted, xml.Saved, message);
        return new(status != "FAILED", status, received, inserted, updated, xml.Saved, xml.Failed, xml.Remaining, message);
    }

    public async Task<TaxInvoiceSyncResult> DownloadMissingXmlAsync(Guid customerId, Guid actor, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        if (!cache.TryGetValue<Session>(CacheKey(actor, customerId), out var session) || session!.ExpiresAt <= DateTime.UtcNow)
            return new(false, "FAILED", 0, 0, 0, 0, 0, 0, "Chưa đăng nhập cổng thuế hoặc phiên đã hết hạn. Nhập captcha để đăng nhập.");
        var xml = await DownloadXmlCore(customerId, actor, session.Token, from, to, ct);
        var message = $"Tải {xml.Saved} XML" + (xml.Failed > 0 ? $", {xml.Failed} hóa đơn không có XML" : "") + (xml.Remaining > 0 ? $", còn {xml.Remaining}+ XML chưa tải" : "") + "."
            + (xml.Error is null ? "" : " Lỗi: " + xml.Error);
        return new(xml.Error is null, xml.Error is null ? (xml.Remaining > 0 ? "PARTIAL" : "SUCCEEDED") : "PARTIAL", 0, 0, 0, xml.Saved, xml.Failed, xml.Remaining, message);
    }

    private async Task<(int Saved, int Failed, int Remaining, string? Error)> DownloadXmlCore(Guid customerId, Guid actor, string token, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var pending = await store.MissingXmlAsync(customerId, from, to, XmlPerRequest + 1);
        int saved = 0, failed = 0, done = 0;
        var clock = Stopwatch.StartNew();
        foreach (var row in pending.Take(XmlPerRequest))
        {
            if (clock.Elapsed > XmlBudget) break;
            try
            {
                var file = await portal.ExportXmlAsync(token, row.Key, ct);
                await store.SaveXmlAsync(customerId, row.Id, file with { FileName = FileName(row) });
                saved++;
            }
            catch (GdtPortalException ex) when (ex.Kind == GdtFailure.NoXml)
            {
                await store.SaveXmlErrorAsync(customerId, row.Id, ex.Message);
                failed++;
            }
            catch (GdtPortalException ex)
            {
                if (ex.Kind == GdtFailure.SessionExpired) EndSession(actor, customerId);
                return (saved, failed, pending.Count - done, ex.Message);
            }
            done++;
        }
        return (saved, failed, pending.Count - done, null);
    }

    // e.g. MUAVAO_0101234567_1C26TAA_123.xml
    public static string FileName(TaxInvoiceRow row) =>
        $"{(row.Direction == TaxInvoiceDirections.Sold ? "BANRA" : "MUAVAO")}_{Safe(row.SellerTaxCode)}_{Safe(row.TemplateCode)}{Safe(row.Series)}_{Safe(row.Number)}.xml";

    private static string Safe(string s) => new(s.Where(c => char.IsLetterOrDigit(c) || c == '-').ToArray());
}
