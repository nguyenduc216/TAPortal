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
                    var result = await portal.ListAsync(session.Token, GdtInvoiceSource.Query, direction, monthFrom, monthTo, state, ct: ct);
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
                var file = await portal.ExportXmlAsync(token, TaxInvoiceSources.Of(row.Source), row.Key, ct);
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

    // ---- Cash-register invoices (SCO): one page per CAPTCHA typed by the staff member ----------------------------------

    public const int ScoMaxDays = 10;

    // Progress of one staff member's cash-register download for one customer, kept in memory next to the GDT session.
    private sealed class ScoJob
    {
        public required Guid SyncId { get; init; }
        public required DateOnly From { get; init; }
        public required DateOnly To { get; init; }
        public required List<GdtInvoiceDirection> Directions { get; init; }
        public int DirectionIndex { get; set; }
        public List<(DateOnly From, DateOnly To)> Chunks { get; set; } = [];
        public int ChunkIndex { get; set; }
        public int MaxDays { get; set; } = ScoMaxDays;
        public string? State { get; set; }
        public HashSet<string> Seen { get; } = new(StringComparer.Ordinal);
        public int Pages { get; set; }
        public int Received { get; set; }
        public int Inserted { get; set; }
        public int Updated { get; set; }
        public bool Done => DirectionIndex >= Directions.Count;
        public GdtInvoiceDirection Direction => Directions[DirectionIndex];
    }

    // Active = a job is running (the page asks for the next CAPTCHA); Current = the period the next CAPTCHA is for.
    public sealed record ScoProgress(bool Active, bool Done, string Message, int Received, int Inserted, int Pages, string? Current);

    private static string ScoKey(Guid actor, Guid customerId) => $"taxinvoice-sco:{actor:N}:{customerId:N}";

    public ScoProgress? ScoStatus(Guid actor, Guid customerId) =>
        cache.TryGetValue<ScoJob>(ScoKey(actor, customerId), out var job) && job is not null && !job.Done
            ? Progress(job, "Nhập captcha để tải trang tiếp theo.") : null;

    public async Task<ScoProgress> StartScoAsync(Guid customerId, Guid actor, DateOnly from, DateOnly to, IReadOnlyList<GdtInvoiceDirection> directions)
    {
        if (SessionExpiresAt(actor, customerId) is not { } expires)
            return new(false, false, "Chưa đăng nhập cổng thuế hoặc phiên đã hết hạn. Đăng nhập trước.", 0, 0, 0, null);
        await CancelScoAsync(customerId, actor);
        var codes = "SCO:" + string.Join(",", directions.Select(TaxInvoiceDirections.Code));
        var job = new ScoJob { SyncId = await store.StartSyncAsync(customerId, from, to, codes, actor), From = from, To = to, Directions = directions.ToList() };
        job.Chunks = TaxInvoicePeriods.Chunks(from, to, job.MaxDays).ToList();
        cache.Set(ScoKey(actor, customerId), job, expires);
        return Progress(job, "Nhập captcha để tải trang đầu tiên.");
    }

    // One page of the current period with the CAPTCHA the staff member typed; then the next page, period or direction.
    public async Task<ScoProgress> ScoStepAsync(Guid customerId, Guid actor, string captchaKey, string captchaValue, CancellationToken ct = default)
    {
        if (!cache.TryGetValue<ScoJob>(ScoKey(actor, customerId), out var job) || job is null || job.Done)
            return new(false, false, "Chưa bắt đầu tải hóa đơn máy tính tiền.", 0, 0, 0, null);
        if (!cache.TryGetValue<Session>(CacheKey(actor, customerId), out var session) || session!.ExpiresAt <= DateTime.UtcNow)
        {
            await FinishScoAsync(customerId, actor, job, "PARTIAL", "Phiên cổng thuế hết hạn giữa chừng.");
            return Progress(job, "Phiên đăng nhập cổng thuế đã hết hạn. Đăng nhập lại rồi tải tiếp kỳ còn thiếu.") with { Active = false };
        }
        var (from, to) = job.Chunks[job.ChunkIndex];
        GdtInvoicePage page;
        try { page = await portal.ListAsync(session.Token, GdtInvoiceSource.Sco, job.Direction, from, to, job.State, captchaKey, captchaValue, ct); }
        catch (GdtPortalException ex) when (ex.Kind == GdtFailure.Captcha)
        {
            return Progress(job, ex.Message);
        }
        catch (GdtPortalException ex) when (ex.Kind == GdtFailure.DateRange && job.State is null && job.MaxDays > 1)
        {
            // GDT sometimes allows fewer than 10 days: split the rest of this direction's range and ask for a new CAPTCHA.
            var limit = Math.Clamp(ex.MaxDays ?? job.MaxDays / 2, 1, job.MaxDays - 1);
            job.MaxDays = limit;
            job.Chunks = job.Chunks.Take(job.ChunkIndex).Concat(TaxInvoicePeriods.Chunks(from, job.To, limit)).ToList();
            return Progress(job, $"Cổng thuế chỉ cho phép {limit} ngày mỗi lần; đã chia lại kỳ. Nhập captcha mới.");
        }
        catch (GdtPortalException ex)
        {
            if (ex.Kind == GdtFailure.SessionExpired) EndSession(actor, customerId);
            await FinishScoAsync(customerId, actor, job, job.Received > 0 ? "PARTIAL" : "FAILED", ex.Message);
            return Progress(job, ex.Message) with { Active = false };
        }
        job.Pages++;
        var records = page.Items.Select(i => GdtInvoiceMapper.FromListItem(i, job.Direction, GdtInvoiceSource.Sco)).OfType<TaxInvoiceRecord>().ToList();
        job.Received += records.Count;
        if (records.Count > 0)
        {
            var saved = await store.UpsertAsync(customerId, records);
            job.Inserted += saved.Inserted; job.Updated += saved.Updated;
        }
        if (page.State is not null && page.Items.Count > 0 && job.Seen.Add(page.State)) job.State = page.State;
        else
        {
            job.State = null;
            job.Seen.Clear();
            if (++job.ChunkIndex >= job.Chunks.Count)
            {
                job.ChunkIndex = 0;
                job.MaxDays = ScoMaxDays;
                if (++job.DirectionIndex < job.Directions.Count) job.Chunks = TaxInvoicePeriods.Chunks(job.From, job.To, job.MaxDays).ToList();
            }
        }
        if (job.Done)
        {
            await FinishScoAsync(customerId, actor, job, "SUCCEEDED", null);
            return new(false, true, $"Đã tải xong hóa đơn máy tính tiền: {job.Received} hóa đơn ({job.Inserted} mới). Bấm \"Tải XML còn thiếu\" để lấy XML.", job.Received, job.Inserted, job.Pages, null);
        }
        return Progress(job, $"Trang vừa tải có {records.Count} hóa đơn. Nhập captcha cho lượt tiếp theo.");
    }

    public async Task CancelScoAsync(Guid customerId, Guid actor)
    {
        if (cache.TryGetValue<ScoJob>(ScoKey(actor, customerId), out var job) && job is not null && !job.Done)
            await FinishScoAsync(customerId, actor, job, job.Received > 0 ? "PARTIAL" : "FAILED", "Nhân viên dừng giữa chừng.");
        cache.Remove(ScoKey(actor, customerId));
    }

    private async Task FinishScoAsync(Guid customerId, Guid actor, ScoJob job, string status, string? error)
    {
        var stoppedAt = job.Done || job.ChunkIndex >= job.Chunks.Count ? "" : $" Dừng ở kỳ bắt đầu {job.Chunks[job.ChunkIndex].From:dd/MM/yyyy}.";
        var message = $"Máy tính tiền: nhận {job.Received} hóa đơn ({job.Inserted} mới, {job.Updated} cập nhật) qua {job.Pages} trang.{stoppedAt}" + (error is null ? "" : " Lỗi: " + error);
        cache.Remove(ScoKey(actor, customerId));
        await store.FinishSyncAsync(job.SyncId, status, job.Received, job.Inserted, 0, message);
    }

    private static ScoProgress Progress(ScoJob job, string message)
    {
        var (f, t) = job.Chunks[job.ChunkIndex];
        var current = $"{TaxInvoiceDirections.Label(TaxInvoiceDirections.Code(job.Direction))}, {f:dd/MM}–{t:dd/MM/yyyy} (kỳ {job.ChunkIndex + 1}/{job.Chunks.Count}{(job.State is null ? "" : ", trang tiếp theo")})";
        return new(true, false, message, job.Received, job.Inserted, job.Pages, current);
    }

    // e.g. MUAVAO_0101234567_1C26TAA_123.xml
    public static string FileName(TaxInvoiceRow row) =>
        $"{(row.Direction == TaxInvoiceDirections.Sold ? "BANRA" : "MUAVAO")}_{Safe(row.SellerTaxCode)}_{Safe(row.TemplateCode)}{Safe(row.Series)}_{Safe(row.Number)}.xml";

    private static string Safe(string s) => new(s.Where(c => char.IsLetterOrDigit(c) || c == '-').ToArray());
}
