using System.Net;
using System.Net.Http.Json;
using System.Net.Mail;
using System.Text;
using System.Text.Json;

namespace TAPortal.Integrations.Notifications;

/// <summary>Result of one send. <see cref="Secrets"/> is set when the channel's tokens were refreshed and must be saved.</summary>
public sealed record SendResult(bool Ok, string? Error = null, Dictionary<string, string>? Secrets = null);

/// <summary>
/// System.Net.Mail writes no Message-ID header and Gmail refuses mail without one (550 5.7.1) after the SMTP server
/// has already accepted it, so the sender sees success while nothing arrives. Every outgoing mail gets one.
/// </summary>
public static class MailIds
{
    public static void Stamp(MailMessage mail)
    {
        var host = mail.From?.Host is { Length: > 0 } h ? h : "localhost";
        mail.Headers["Message-ID"] = $"<{Guid.NewGuid():N}@{host}>";
    }
}

public interface INotificationTransport
{
    /// <summary>Sends one message through <paramref name="channel"/>; never throws for a channel-side failure.</summary>
    Task<SendResult> SendAsync(NotificationChannel channel, IReadOnlyDictionary<string, string> secrets, OutboxMessage message, CancellationToken ct);

    /// <summary>
    /// Reads a ZNS template (status and parameters) through a Zalo OA channel; never throws for a Zalo-side failure.
    /// <see cref="ZaloTemplateRead.Secrets"/> is set when the tokens were refreshed and must be saved.
    /// </summary>
    Task<ZaloTemplateRead> ReadZaloTemplateAsync(NotificationChannel channel, IReadOnlyDictionary<string, string> secrets, string templateId, CancellationToken ct) =>
        Task.FromResult(new ZaloTemplateRead(null, "Chưa hỗ trợ đọc mẫu từ Zalo."));

    /// <summary>
    /// Sends an OA chat message (Zalo "tin Tư vấn", message/cs) to a Zalo user of the OA: text, or a picture from
    /// <paramref name="imageUrl"/> with the text as its caption. Zalo accepts it only within 7 days of the user's last
    /// interaction with the OA. Never throws for a Zalo-side failure; <see cref="SendResult.Secrets"/> as for SendAsync.
    /// </summary>
    Task<SendResult> SendZaloChatAsync(NotificationChannel channel, IReadOnlyDictionary<string, string> secrets, string userId, string text, string? imageUrl, CancellationToken ct) =>
        Task.FromResult(new SendResult(false, "Chưa hỗ trợ nhắn tin Zalo OA."));

    /// <summary>
    /// Operator 2026-12-03: the same chat message with buttons the user taps to open a link (Zalo "oa.open.url", at most 5).
    /// No buttons: the plain message above.
    /// </summary>
    Task<SendResult> SendZaloChatAsync(NotificationChannel channel, IReadOnlyDictionary<string, string> secrets, string userId, string text, string? imageUrl,
        IReadOnlyList<ZaloOaButton> buttons, CancellationToken ct) =>
        SendZaloChatAsync(channel, secrets, userId, text, imageUrl, ct);

    /// <summary>
    /// Sends Zalo's "request user info" card (message/cs, template request_user_info): the user taps it to share the phone of
    /// their Zalo account, which Zalo reports with the user_submit_info webhook event. Same rules and result as SendZaloChatAsync.
    /// </summary>
    Task<SendResult> RequestZaloUserInfoAsync(NotificationChannel channel, IReadOnlyDictionary<string, string> secrets, string userId, string title, string subtitle, string imageUrl, CancellationToken ct) =>
        Task.FromResult(new SendResult(false, "Chưa hỗ trợ nhắn tin Zalo OA."));
}

/// <summary>One parameter of a ZNS template as Zalo declares it. Type: STRING / NUMBER / DATE.</summary>
public sealed record ZaloTemplateParam(string Name, string Type, int? MaxLength, bool Required);

/// <summary>A ZNS template read from Zalo (template/info). Status: ENABLE / PENDING_REVIEW / REJECT / DISABLE / DELETE.</summary>
public sealed record ZaloTemplateInfo(string TemplateId, string? Name, string Status, IReadOnlyList<ZaloTemplateParam> Params, string? Reason = null)
{
    public bool Approved => Status == "ENABLE";

    public string StatusLabel => Status switch
    {
        "ENABLE" => "Đã duyệt, đang hoạt động",
        "PENDING_REVIEW" => "Đang chờ Zalo duyệt",
        "REJECT" => "Bị Zalo từ chối",
        "DISABLE" => "Đã bị tắt",
        "DELETE" => "Đã bị xóa",
        _ => Status
    };
}

public sealed record ZaloTemplateRead(ZaloTemplateInfo? Info, string? Error, Dictionary<string, string>? Secrets = null);

/// <summary>
/// SMTP (System.Net.Mail, STARTTLS), Telegram Bot API sendMessage, and Zalo ZNS (message/template, with the OA access token
/// refreshed from the refresh token when Zalo says it expired; Zalo refresh tokens are single use, so the new pair is
/// returned to be saved). Only the fixed Telegram/Zalo hosts are called; a company's SMTP host must be public.
/// </summary>
public sealed class NotificationTransport(IHttpClientFactory http) : INotificationTransport
{
    public const string HttpClientName = "notifications";

    public async Task<SendResult> SendAsync(NotificationChannel channel, IReadOnlyDictionary<string, string> secrets, OutboxMessage message, CancellationToken ct)
    {
        try
        {
            return channel.Channel switch
            {
                NotificationChannelKind.Smtp => await SmtpAsync(channel, secrets, message, ct),
                NotificationChannelKind.TelegramBot or NotificationChannelKind.TelegramGroup => await TelegramAsync(secrets, message, ct),
                NotificationChannelKind.ZaloOa => await ZaloAsync(channel, secrets, message, ct),
                _ => new(false, "Kênh không được hỗ trợ")
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or SmtpException or IOException or TaskCanceledException or JsonException or InvalidOperationException or FormatException)
        {
            return new(false, Cut(ex.GetType().Name + ": " + ex.Message));
        }
    }

    private static string? Get(IReadOnlyDictionary<string, string> d, string key) => d.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v) ? v : null;
    private static string Cut(string s) => s.Length <= 450 ? s : s[..450];

    private static async Task<SendResult> SmtpAsync(NotificationChannel c, IReadOnlyDictionary<string, string> secrets, OutboxMessage m, CancellationToken ct)
    {
        var host = Get(c.Settings, "host"); var from = Get(c.Settings, "fromAddress");
        if (host is null || from is null || !int.TryParse(Get(c.Settings, "port"), out var port)) return new(false, "Thiếu cấu hình SMTP");
        if (!NotificationCatalog.Mail(m.Recipient)) return new(false, "Email người nhận không hợp lệ");
        if (c.Scope == NotificationScope.Customer && !await PublicHostGuard.IsPublicAsync(host, ct)) return new(false, "Máy chủ SMTP phải là địa chỉ công khai trên Internet");
        using var mail = new MailMessage { From = new MailAddress(from, Get(c.Settings, "fromName") ?? from, Encoding.UTF8), Subject = m.Subject ?? "Thông báo", SubjectEncoding = Encoding.UTF8, BodyEncoding = Encoding.UTF8, Body = m.Body };
        mail.To.Add(m.Recipient);
        MailIds.Stamp(mail);
        using var smtp = new SmtpClient(host, port) { EnableSsl = true, DeliveryMethod = SmtpDeliveryMethod.Network, Timeout = 20000 };
        if (Get(c.Settings, "username") is string user) smtp.Credentials = new NetworkCredential(user, Get(secrets, "password"));
        await smtp.SendMailAsync(mail, ct);
        return new(true);
    }

    private async Task<SendResult> TelegramAsync(IReadOnlyDictionary<string, string> secrets, OutboxMessage m, CancellationToken ct)
    {
        var token = Get(secrets, "botToken");
        if (!NotificationCatalog.TelegramToken(token)) return new(false, "Thiếu hoặc sai bot token");
        if (!NotificationCatalog.TelegramChat(m.Recipient)) return new(false, "Chat ID không hợp lệ");
        var text = m.Subject is null ? m.Body : m.Subject + "\n" + m.Body;
        using var response = await http.CreateClient(HttpClientName).PostAsJsonAsync($"https://api.telegram.org/bot{token}/sendMessage",
            new { chat_id = m.Recipient, text, disable_web_page_preview = true }, ct);
        if (response.IsSuccessStatusCode) return new(true);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return new(false, Cut($"Telegram {(int)response.StatusCode}: {(doc.RootElement.TryGetProperty("description", out var d) ? d.GetString() : "")}"));
    }

    private async Task<SendResult> ZaloAsync(NotificationChannel c, IReadOnlyDictionary<string, string> secrets, OutboxMessage m, CancellationToken ct)
    {
        if (Get(c.Settings, "templateId") is not string templateId) return new(false, "Thiếu mã mẫu ZNS");
        if (NotificationCatalog.ZaloPhone(m.Recipient) is not string phone) return new(false, "Số điện thoại người nhận không hợp lệ");
        var data = m.TemplateData ?? new Dictionary<string, string>();
        Dictionary<string, string>? refreshed = null;
        var access = Get(secrets, "accessToken");
        if (access is null)
        {
            (refreshed, var error) = await RefreshAsync(c, secrets, ct);
            if (refreshed is null) return new(false, error);
            access = refreshed["accessToken"];
        }
        var (code, message) = await ZnsAsync(access, phone, templateId, data, m.EventKey, ct);
        if (code is -124 or -216 && refreshed is null)   // access token expired / invalid: refresh once
        {
            (refreshed, var error) = await RefreshAsync(c, secrets, ct);
            if (refreshed is null) return new(false, error);
            (code, message) = await ZnsAsync(refreshed["accessToken"], phone, templateId, data, m.EventKey, ct);
        }
        return code == 0 ? new(true, null, refreshed) : new(false, Cut($"Zalo {code}: {message}"), refreshed);
    }

    public async Task<ZaloTemplateRead> ReadZaloTemplateAsync(NotificationChannel c, IReadOnlyDictionary<string, string> secrets, string templateId, CancellationToken ct)
    {
        if (!NotificationCatalog.TemplateId(templateId)) return new(null, "Mã mẫu ZNS chỉ gồm chữ và số.");
        try
        {
            Dictionary<string, string>? refreshed = null;
            var access = Get(secrets, "accessToken");
            if (access is null)
            {
                (refreshed, var error) = await RefreshAsync(c, secrets, ct);
                if (refreshed is null) return new(null, error);
                access = refreshed["accessToken"];
            }
            var (code, message, info) = await TemplateInfoAsync(access, templateId, ct);
            if (code is -124 or -216 && refreshed is null)
            {
                (refreshed, var error) = await RefreshAsync(c, secrets, ct);
                if (refreshed is null) return new(null, error);
                (code, message, info) = await TemplateInfoAsync(refreshed["accessToken"], templateId, ct);
            }
            return code == 0 && info is not null ? new(info, null, refreshed) : new(null, Cut($"Zalo {code}: {message}"), refreshed);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return new(null, Cut("Không đọc được mẫu từ Zalo: " + ex.Message));
        }
    }

    public Task<SendResult> SendZaloChatAsync(NotificationChannel c, IReadOnlyDictionary<string, string> secrets, string userId, string text, string? imageUrl, CancellationToken ct) =>
        ChatAsync(c, secrets, userId, imageUrl is null
            ? new { text }
            : new { text, attachment = new { type = "template", payload = new { template_type = "media", elements = new[] { new { media_type = "image", url = imageUrl } } } } }, ct);

    public Task<SendResult> SendZaloChatAsync(NotificationChannel c, IReadOnlyDictionary<string, string> secrets, string userId, string text, string? imageUrl,
        IReadOnlyList<ZaloOaButton> buttons, CancellationToken ct)
    {
        if (buttons.Count == 0) return SendZaloChatAsync(c, secrets, userId, text, imageUrl, ct);
        var b = buttons.Take(ZaloOaButton.Max).Select(x => new { title = x.Title, type = "oa.open.url", payload = new { url = x.Url } }).ToArray();
        return ChatAsync(c, secrets, userId, imageUrl is null
            ? new { text, attachment = new { type = "template", payload = new { buttons = b } } }
            : new { text, attachment = new { type = "template", payload = new { template_type = "media", elements = new[] { new { media_type = "image", url = imageUrl } }, buttons = b } } }, ct);
    }

    public Task<SendResult> RequestZaloUserInfoAsync(NotificationChannel c, IReadOnlyDictionary<string, string> secrets, string userId, string title, string subtitle, string imageUrl, CancellationToken ct) =>
        ChatAsync(c, secrets, userId, new
        {
            attachment = new { type = "template", payload = new { template_type = "request_user_info", elements = new[] { new { title, subtitle, image_url = imageUrl } } } }
        }, ct);

    private async Task<SendResult> ChatAsync(NotificationChannel c, IReadOnlyDictionary<string, string> secrets, string userId, object message, CancellationToken ct)
    {
        if (!ZaloOaChatText.UserId(userId)) return new(false, "Mã người dùng Zalo không hợp lệ");
        try
        {
            Dictionary<string, string>? refreshed = null;
            var access = Get(secrets, "accessToken");
            if (access is null)
            {
                (refreshed, var error) = await RefreshAsync(c, secrets, ct);
                if (refreshed is null) return new(false, error);
                access = refreshed["accessToken"];
            }
            var (code, text) = await CsAsync(access, userId, message, ct);
            if (code is -124 or -216 && refreshed is null)
            {
                (refreshed, var error) = await RefreshAsync(c, secrets, ct);
                if (refreshed is null) return new(false, error);
                (code, text) = await CsAsync(refreshed["accessToken"], userId, message, ct);
            }
            return code == 0 ? new(true, null, refreshed) : new(false, Cut($"Zalo {code}: {text}"), refreshed);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return new(false, Cut("Không gửi được tin Zalo OA: " + ex.Message));
        }
    }

    private async Task<(int Code, string? Message)> CsAsync(string accessToken, string userId, object message, CancellationToken ct)
    {
        var body = new { recipient = new { user_id = userId }, message };
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://openapi.zalo.me/v3.0/oa/message/cs") { Content = JsonContent.Create(body) };
        request.Headers.Add("access_token", accessToken);
        using var response = await http.CreateClient(HttpClientName).SendAsync(request, ct);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var root = doc.RootElement;
        return (root.TryGetProperty("error", out var e) && e.TryGetInt32(out var code) ? code : (int)response.StatusCode,
            root.TryGetProperty("message", out var msg) && msg.ValueKind == JsonValueKind.String ? msg.GetString() : null);
    }

    private async Task<(int Code, string? Message, ZaloTemplateInfo? Info)> TemplateInfoAsync(string accessToken, string templateId, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://business.openapi.zalo.me/template/info/v2?template_id=" + Uri.EscapeDataString(templateId));
        request.Headers.Add("access_token", accessToken);
        using var response = await http.CreateClient(HttpClientName).SendAsync(request, ct);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var root = doc.RootElement;
        var code = root.TryGetProperty("error", out var e) && e.TryGetInt32(out var n) ? n : (int)response.StatusCode;
        var message = root.TryGetProperty("message", out var msg) && msg.ValueKind == JsonValueKind.String ? msg.GetString() : null;
        return code == 0 && root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object ? (0, message, ZaloTemplateJson.Parse(templateId, data)) : (code == 0 ? -1 : code, message, null);
    }

    private async Task<(int Code, string? Message)> ZnsAsync(string accessToken, string phone, string templateId, IReadOnlyDictionary<string, string> data, string tracking, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://business.openapi.zalo.me/message/template")
        {
            Content = JsonContent.Create(new { phone, template_id = templateId, template_data = data, tracking_id = tracking.Length <= 48 ? tracking : tracking[^48..] })
        };
        request.Headers.Add("access_token", accessToken);
        using var response = await http.CreateClient(HttpClientName).SendAsync(request, ct);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var root = doc.RootElement;
        return (root.TryGetProperty("error", out var e) && e.TryGetInt32(out var code) ? code : (int)response.StatusCode, root.TryGetProperty("message", out var msg) ? msg.GetString() : null);
    }

    private async Task<(Dictionary<string, string>? Secrets, string? Error)> RefreshAsync(NotificationChannel c, IReadOnlyDictionary<string, string> secrets, CancellationToken ct)
    {
        if (Get(c.Settings, "appId") is not string appId || Get(secrets, "appSecret") is not string appSecret || Get(secrets, "refreshToken") is not string refresh)
            return (null, "Thiếu App ID / secret key / refresh token Zalo");
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://oauth.zaloapp.com/v4/oa/access_token")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["refresh_token"] = refresh, ["app_id"] = appId, ["grant_type"] = "refresh_token" })
        };
        request.Headers.Add("secret_key", appSecret);
        using var response = await http.CreateClient(HttpClientName).SendAsync(request, ct);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var root = doc.RootElement;
        if (root.TryGetProperty("access_token", out var a) && a.GetString() is { Length: > 0 } access && root.TryGetProperty("refresh_token", out var r) && r.GetString() is { Length: > 0 } next)
            return (new Dictionary<string, string>(secrets) { ["accessToken"] = access, ["refreshToken"] = next }, null);
        return (null, Cut("Không làm mới được access token Zalo: " + (root.TryGetProperty("error_description", out var d) ? d.GetString() : root.GetRawText())));
    }
}

/// <summary>Reads the "data" object of Zalo's template/info answer; tolerant of missing fields.</summary>
public static class ZaloTemplateJson
{
    public static ZaloTemplateInfo Parse(string templateId, JsonElement data)
    {
        static string? Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) ? v.ValueKind switch
        {
            JsonValueKind.String => v.GetString(),
            JsonValueKind.Number => v.GetRawText(),
            _ => null
        } : null;
        var list = new List<ZaloTemplateParam>();
        if ((data.TryGetProperty("listParams", out var ps) || data.TryGetProperty("params", out ps)) && ps.ValueKind == JsonValueKind.Array)
            foreach (var p in ps.EnumerateArray())
            {
                if (p.ValueKind != JsonValueKind.Object || Str(p, "name") is not { Length: > 0 } name) continue;
                var max = p.TryGetProperty("maxLength", out var m) && m.TryGetInt32(out var len) ? len : (int?)null;
                var required = !p.TryGetProperty("require", out var r) || r.ValueKind != JsonValueKind.False;
                list.Add(new(name, (Str(p, "type") ?? "STRING").ToUpperInvariant(), max, required));
            }
        return new(Str(data, "templateId") ?? templateId, Str(data, "templateName"), (Str(data, "status") ?? "UNKNOWN").ToUpperInvariant(), list, Str(data, "reason"));
    }
}
