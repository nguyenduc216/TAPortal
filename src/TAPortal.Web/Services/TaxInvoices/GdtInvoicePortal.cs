using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace TAPortal.Web.Services.TaxInvoices;

// TAX-INVOICE-DOWNLOAD: client for the lookup API behind hoadondientu.gdt.gov.vn (the same calls the portal's own web
// page makes). It is not a published API: GDT may change it at any time, so every unexpected answer becomes a
// GdtPortalException with a message staff can act on. The CAPTCHA is never solved here: the image is shown to the
// staff member, who types the code (operator decision 2026-11-30, manual CAPTCHA).
public sealed class GdtPortalOptions
{
    public const string SectionName = "TaxInvoicePortal";
    public string BaseUrl { get; set; } = "https://hoadondientu.gdt.gov.vn/api";
    public string SiteUrl { get; set; } = "https://hoadondientu.gdt.gov.vn";
    public int TimeoutSeconds { get; set; } = 60;
}

public enum GdtInvoiceDirection { Sold, Purchase }

// Query = ordinary e-invoices (/query); Sco = invoices from cash registers (/sco-query: at most 10 days per query and a
// fresh CAPTCHA for every page).
public enum GdtInvoiceSource { Query, Sco }

public enum GdtFailure { Unavailable, Captcha, Credentials, SessionExpired, DateRange, BadResponse, NoXml }

public sealed class GdtPortalException(GdtFailure kind, string message, int? maxDays = null) : Exception(message)
{
    public GdtFailure Kind { get; } = kind;
    // DateRange: the longest range GDT accepts, read from its message ("... không được lớn hơn 5 ngày").
    public int? MaxDays { get; } = maxDays;
}

// Svg is the raw image markup from GDT; it is only ever rendered through an <img src="data:image/svg+xml;base64,...">,
// where scripts in an SVG never run.
public sealed record GdtCaptcha(string Key, string Svg);

public sealed record GdtInvoicePage(IReadOnlyList<JsonElement> Items, int Total, string? State);

// The four fields GDT uses to identify one invoice.
public sealed record GdtInvoiceKey(string SellerTaxCode, string TemplateCode, string Series, string Number);

public sealed record GdtXmlFile(string FileName, byte[] Content);

public interface IGdtInvoicePortal
{
    Task<GdtCaptcha> GetCaptchaAsync(CancellationToken ct = default);
    Task<string> LoginAsync(string username, string password, string captchaKey, string captchaValue, CancellationToken ct = default);
    // One page (at most 50 invoices) of invoices issued between from and to (inclusive), newest first; state = cursor of the next page.
    // Sco needs a fresh CAPTCHA (key + typed value) for every page.
    Task<GdtInvoicePage> ListAsync(string token, GdtInvoiceSource source, GdtInvoiceDirection direction, DateOnly from, DateOnly to, string? state,
        string? captchaKey = null, string? captchaValue = null, CancellationToken ct = default);
    Task<GdtXmlFile> ExportXmlAsync(string token, GdtInvoiceSource source, GdtInvoiceKey key, CancellationToken ct = default);
}

public sealed class GdtInvoicePortal(HttpClient http, IOptions<GdtPortalOptions> options) : IGdtInvoicePortal
{
    public const int PageSize = 50;               // GDT answers HTTP 500 to size=100
    private const int MaxXmlBytes = 10 * 1024 * 1024;
    private readonly GdtPortalOptions o = options.Value;

    public async Task<GdtCaptcha> GetCaptchaAsync(CancellationToken ct = default)
    {
        using var request = Request(HttpMethod.Get, "/captcha", null, o.SiteUrl + "/");
        using var json = await SendJsonAsync(request, ct);
        var key = Text(json.RootElement, "key");
        var svg = Text(json.RootElement, "content");
        if (string.IsNullOrWhiteSpace(key) || svg is null || !svg.TrimStart().StartsWith("<svg", StringComparison.OrdinalIgnoreCase))
            throw new GdtPortalException(GdtFailure.BadResponse, "Cổng thuế trả mã captcha không đúng định dạng.");
        return new(key, svg);
    }

    public async Task<string> LoginAsync(string username, string password, string captchaKey, string captchaValue, CancellationToken ct = default)
    {
        using var request = Request(HttpMethod.Post, "/security-taxpayer/authenticate", null, o.SiteUrl + "/");
        request.Headers.TryAddWithoutValidation("Origin", o.SiteUrl);
        request.Content = new StringContent(JsonSerializer.Serialize(new { username, password, cvalue = captchaValue, ckey = captchaKey }), Encoding.UTF8, "application/json");
        using var response = await SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        var message = MessageOf(body);
        if (message is not null && message.Contains("captcha", StringComparison.OrdinalIgnoreCase))
            throw new GdtPortalException(GdtFailure.Captcha, "Mã captcha không đúng hoặc đã hết hạn. Lấy mã mới và nhập lại.");
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden || (!response.IsSuccessStatusCode && message is not null))
            throw new GdtPortalException(GdtFailure.Credentials, "Cổng thuế từ chối đăng nhập: " + (message ?? "sai tên đăng nhập hoặc mật khẩu") + ". Kiểm tra tài khoản trong tab Tài khoản hệ thống.");
        if (!response.IsSuccessStatusCode) throw Unavailable(response.StatusCode);
        string? token;
        try { using var json = JsonDocument.Parse(body); token = Text(json.RootElement, "token"); }
        catch (JsonException) { token = null; }
        if (string.IsNullOrWhiteSpace(token))
            throw new GdtPortalException(message is null ? GdtFailure.BadResponse : GdtFailure.Credentials, message is null ? "Cổng thuế không trả phiên đăng nhập." : "Đăng nhập không thành công: " + message);
        return token;
    }

    public static string Prefix(GdtInvoiceSource source) => source == GdtInvoiceSource.Sco ? "/sco-query" : "/query";

    public async Task<GdtInvoicePage> ListAsync(string token, GdtInvoiceSource source, GdtInvoiceDirection direction, DateOnly from, DateOnly to, string? state,
        string? captchaKey = null, string? captchaValue = null, CancellationToken ct = default)
    {
        var search = $"tdlap=ge={from:dd/MM/yyyy}T00:00:00;tdlap=le={to:dd/MM/yyyy}T23:59:59";
        var path = $"{Prefix(source)}/invoices/{(direction == GdtInvoiceDirection.Sold ? "sold" : "purchase")}?sort=tdlap%3Adesc&size={PageSize}&search={Uri.EscapeDataString(search)}";
        if (!string.IsNullOrWhiteSpace(state)) path += "&state=" + Uri.EscapeDataString(state);
        if (source == GdtInvoiceSource.Sco)
        {
            if (string.IsNullOrWhiteSpace(captchaKey) || string.IsNullOrWhiteSpace(captchaValue))
                throw new GdtPortalException(GdtFailure.Captcha, "Hóa đơn máy tính tiền cần mã captcha cho mỗi trang.");
            path += "&ckey=" + Uri.EscapeDataString(captchaKey) + "&cvalue=" + Uri.EscapeDataString(captchaValue.Trim());
        }
        using var request = Request(HttpMethod.Get, path, token, o.SiteUrl + "/tra-cuu/tra-cuu-hoa-don");
        using var json = await SendJsonAsync(request, ct);
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("datas", out var datas) || datas.ValueKind != JsonValueKind.Array)
            throw new GdtPortalException(GdtFailure.BadResponse, "Danh sách hóa đơn từ cổng thuế thiếu dữ liệu (datas).");
        var items = datas.EnumerateArray().Select(e => e.Clone()).ToList();
        var total = root.TryGetProperty("total", out var t) && t.TryGetInt32(out var n) ? n : items.Count;
        var next = Text(root, "state");
        return new(items, total, string.IsNullOrWhiteSpace(next) ? null : next.Trim());
    }

    public async Task<GdtXmlFile> ExportXmlAsync(string token, GdtInvoiceSource source, GdtInvoiceKey key, CancellationToken ct = default)
    {
        var path = $"{Prefix(source)}/invoices/export-xml?nbmst={Uri.EscapeDataString(key.SellerTaxCode)}&khhdon={Uri.EscapeDataString(key.Series)}&shdon={Uri.EscapeDataString(key.Number)}&khmshdon={Uri.EscapeDataString(key.TemplateCode)}";
        using var request = Request(HttpMethod.Get, path, token, o.SiteUrl + "/tra-cuu/tra-cuu-hoa-don");
        request.Headers.Accept.Clear();
        request.Headers.TryAddWithoutValidation("Accept", "application/zip, application/xml, application/octet-stream, */*");
        using var response = await SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.Unauthorized) throw Expired();
        if ((int)response.StatusCode >= 500 || response.StatusCode == HttpStatusCode.NotFound)
            throw new GdtPortalException(GdtFailure.NoXml, "Cổng thuế không cung cấp file XML cho hóa đơn này.");
        if (!response.IsSuccessStatusCode) throw Unavailable(response.StatusCode);
        var bytes = await response.Content.ReadAsByteArrayAsync(ct);
        return ExtractXml(bytes, $"{key.SellerTaxCode}_{key.TemplateCode}{key.Series}_{key.Number}.xml");
    }

    // GDT answers a ZIP holding invoice.xml (plus a details.js viewer); a few answers are the XML itself.
    public static GdtXmlFile ExtractXml(byte[] bytes, string fileName)
    {
        if (bytes.Length > 1 && bytes[0] == (byte)'P' && bytes[1] == (byte)'K')
        {
            try
            {
                using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
                var entry = zip.Entries.Where(e => e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(e => e.Name.Equals("invoice.xml", StringComparison.OrdinalIgnoreCase)).FirstOrDefault()
                    ?? throw new GdtPortalException(GdtFailure.NoXml, "File tải về không chứa XML hóa đơn.");
                if (entry.Length > MaxXmlBytes) throw new GdtPortalException(GdtFailure.BadResponse, "File XML vượt quá 10 MB.");
                using var s = entry.Open();
                using var m = new MemoryStream();
                s.CopyTo(m);
                return new(fileName, m.ToArray());
            }
            catch (InvalidDataException) { throw new GdtPortalException(GdtFailure.BadResponse, "File ZIP tải về bị lỗi."); }
        }
        var head = Encoding.UTF8.GetString(bytes, 0, Math.Min(bytes.Length, 200)).TrimStart('﻿', ' ', '\r', '\n', '\t');
        if (head.StartsWith("<?xml", StringComparison.Ordinal) || head.StartsWith("<HDon", StringComparison.Ordinal))
        {
            if (bytes.Length > MaxXmlBytes) throw new GdtPortalException(GdtFailure.BadResponse, "File XML vượt quá 10 MB.");
            return new(fileName, bytes);
        }
        throw new GdtPortalException(GdtFailure.NoXml, "Cổng thuế không trả file XML cho hóa đơn này.");
    }

    private HttpRequestMessage Request(HttpMethod method, string path, string? token, string referer)
    {
        var request = new HttpRequestMessage(method, o.BaseUrl.TrimEnd('/') + path);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/plain"));
        request.Headers.AcceptLanguage.ParseAdd("vi-VN,vi;q=0.9");
        request.Headers.TryAddWithoutValidation("Referer", referer);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        try { return await http.SendAsync(request, ct); }
        catch (HttpRequestException) { throw new GdtPortalException(GdtFailure.Unavailable, "Không kết nối được cổng hóa đơn điện tử (hoadondientu.gdt.gov.vn). Thử lại sau."); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new GdtPortalException(GdtFailure.Unavailable, "Cổng hóa đơn điện tử phản hồi quá chậm. Thử lại sau hoặc chọn kỳ ngắn hơn."); }
    }

    private async Task<JsonDocument> SendJsonAsync(HttpRequestMessage request, CancellationToken ct)
    {
        using var response = await SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (response.StatusCode == HttpStatusCode.Unauthorized) throw Expired();
        if (response.StatusCode == HttpStatusCode.BadRequest)
        {
            var message = MessageOf(body);
            if (message is not null && message.Contains("captcha", StringComparison.OrdinalIgnoreCase))
                throw new GdtPortalException(GdtFailure.Captcha, "Mã captcha không đúng hoặc đã hết hạn. Nhập mã mới.");
            if (message is not null && message.Contains("ngày", StringComparison.OrdinalIgnoreCase))
            {
                var days = System.Text.RegularExpressions.Regex.Match(message, @"(\d+)\s*ngày");
                throw new GdtPortalException(GdtFailure.DateRange, "Cổng thuế từ chối khoảng ngày: " + message, days.Success ? int.Parse(days.Groups[1].Value) : null);
            }
            throw new GdtPortalException(GdtFailure.BadResponse, "Cổng thuế từ chối yêu cầu: " + (message ?? "HTTP 400"));
        }
        if (!response.IsSuccessStatusCode) throw Unavailable(response.StatusCode);
        try { return JsonDocument.Parse(body); }
        catch (JsonException) { throw new GdtPortalException(GdtFailure.BadResponse, "Cổng thuế trả dữ liệu không phải JSON."); }
    }

    private static GdtPortalException Expired() => new(GdtFailure.SessionExpired, "Phiên đăng nhập cổng thuế đã hết hạn. Nhập captcha để đăng nhập lại.");

    private static GdtPortalException Unavailable(HttpStatusCode status) =>
        new(GdtFailure.Unavailable, $"Cổng hóa đơn điện tử đang lỗi (HTTP {(int)status}). Thử lại sau.");

    private static string? MessageOf(string body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            return json.RootElement.ValueKind == JsonValueKind.Object ? Text(json.RootElement, "message") : null;
        }
        catch (JsonException) { return null; }
    }

    internal static string? Text(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) ? v.ValueKind switch
        {
            JsonValueKind.String => v.GetString(),
            JsonValueKind.Number => v.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => null
        } : null;
}
