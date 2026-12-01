using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace TAPortal.Integrations.Notifications;

// Operator 2026-12-01: T.A's Zalo OA chats with the buyers of the companies that share it ("Doanh nghiệp dùng chung OA").
// Zalo lets an OA chat (message/cs, with a picture) only with a user who interacted with it in the last 7 days, so:
//   1. a buyer who sends the OA an order code (DH261201-0002) is asked, once, to share the phone of their Zalo account (Zalo's
//      request_user_info card; Zalo vouches for the phone). Order codes are sequential and guessable, so a Zalo user is linked
//      only to the phone Zalo reports, never to the phone of an order someone names;
//   2. once linked, the open orders of that phone are sent as QR pictures, a code is answered only for an order of that phone,
//      and later orders for that phone go to the chat, while the 7 days last.
// The webhook (POST /zalo/oa on the webhook site) checks Zalo's signature with the OA Secret Key, stores the event and answers
// 200 at once; the worker answers the buyer. Other messages (T.A's own consultation chats) are left to the OA's staff.

/// <summary>Pure helpers: order codes in a chat text, Zalo user ids, the domain-verification code, captions.</summary>
public static partial class ZaloOaChatText
{
    /// <summary>Zalo keeps the chat open this long after the user's last interaction (API).</summary>
    public static readonly TimeSpan ChatWindow = TimeSpan.FromDays(7);

    [GeneratedRegex(@"(?<![A-Za-z0-9])DH\s*-?\s*(\d{6})\s*-?\s*(\d{4})(?![0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OrderCodePattern();

    /// <summary>The order number (DHyyMMdd-NNNN, as Hóa đơn tự động writes it) in a chat text, also from the transfer note form DHyyMMddNNNN.</summary>
    public static string? OrderCode(string? text) =>
        text is { Length: > 0 } && OrderCodePattern().Match(text) is { Success: true } m ? $"DH{m.Groups[1].Value}-{m.Groups[2].Value}" : null;

    /// <summary>Events Zalo counts as the user interacting with the OA (they open the 7-day chat window).</summary>
    public static bool Interaction(string eventName) => eventName == "follow"
        || eventName.StartsWith("user_", StringComparison.Ordinal) && eventName is not ("user_received_message" or "user_seen_message");

    public static bool UserId(string? value) => value is { Length: > 0 and <= 40 } && value.All(char.IsAsciiLetterOrDigit);

    public static bool Verifier(string? value) => value is { Length: > 0 and <= 100 } && value.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_');

    /// <summary>The page Zalo downloads to verify the domain (file zalo_verifier&lt;code&gt;.html, or the same meta tag).</summary>
    public static string VerifierPage(string code) =>
        $"<!DOCTYPE html><html><head><meta charset=\"utf-8\"><meta property=\"zalo-platform-site-verification\" content=\"{code}\" /><meta name=\"zalo-platform-site-verification\" content=\"{code}\" /></head><body>There Is No Limit To What You Can Accomplish Using Zalo!</body></html>";

    public static string Money(decimal amount) => amount.ToString("#,##0", CultureInfo.InvariantCulture).Replace(',', '.') + " ₫";

    public static string QrCaption(ZaloOaOrder o, string payUrl) =>
        $"Mã QR thanh toán đơn hàng {o.OrderNo} của {o.CompanyName}.\nSố tiền cần thanh toán: {Money(Math.Max(0, o.Amount - o.PaidAmount))}.\n" +
        $"Quét mã bằng ứng dụng ngân hàng để thanh toán được xác nhận tự động, hoặc mở: {payUrl}";

    public const string NotFound = "Không tìm thấy đơn hàng đang chờ thanh toán với mã này cho số điện thoại Zalo của bạn. Vui lòng kiểm tra lại mã đơn, hoặc mở đường dẫn thanh toán trong tin nhắn người bán gửi.";
    /// <summary>The event result recorded when the share-phone card was sent (also how "asked in the last 7 days" is found).</summary>
    public const string AskedResult = "Đã gửi yêu cầu chia sẻ số điện thoại";
    public const string AskTitle ="Nhận mã QR thanh toán qua Zalo";
    public const string AskSubtitle = "Bấm để chia sẻ số điện thoại Zalo của bạn. Mã QR các đơn hàng đặt bằng số điện thoại này sẽ được gửi tại đây.";
    public const string Linked = "Đã ghi nhận số điện thoại Zalo của bạn. Mã QR thanh toán các đơn hàng mới đặt bằng số điện thoại này sẽ được gửi tại đây.";
}

/// <summary>X-ZEvent-Signature: "mac=" + sha256(appId + body + timestamp + OA Secret Key), hex.</summary>
public static class ZaloOaSignature
{
    public static string Mac(string appId, string body, string timestamp, string oaSecretKey) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(appId + body + timestamp + oaSecretKey))).ToLowerInvariant();

    public static bool Verify(string appId, string body, string timestamp, string oaSecretKey, string? header)
    {
        var sent = (header ?? "").Trim();
        if (sent.StartsWith("mac=", StringComparison.OrdinalIgnoreCase)) sent = sent[4..];
        var expected = Mac(appId, body, timestamp, oaSecretKey);
        return sent.Length == expected.Length && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(sent.ToLowerInvariant()), Encoding.ASCII.GetBytes(expected));
    }
}

/// <summary>One webhook event as stored. Text only for a text message.</summary>
public sealed record ZaloOaEvent(string EventName, string? UserId, string? MessageId, string? Text, string AppId, string Timestamp)
{
    /// <summary>Reads Zalo's webhook JSON; null when it is not an OA event (no event_name / app_id / timestamp).</summary>
    public static ZaloOaEvent? Parse(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            static string? Str(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v)
                ? v.ValueKind switch { JsonValueKind.String => v.GetString(), JsonValueKind.Number => v.GetRawText(), _ => null } : null;
            static JsonElement Obj(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Object ? v : default;
            if (Str(root, "event_name") is not { Length: > 0 } name || Str(root, "app_id") is not { Length: > 0 } app || Str(root, "timestamp") is not { Length: > 0 } ts) return null;
            // The Zalo user: sender of a user_* message, follower of follow/unfollow; never the OA itself.
            var user = name.StartsWith("user_", StringComparison.Ordinal) ? Str(Obj(root, "sender"), "id") ?? Str(Obj(root, "follower"), "id") ?? Str(root, "user_id")
                : name is "follow" or "unfollow" ? Str(Obj(root, "follower"), "id") : null;
            var message = Obj(root, "message");
            // user_submit_info: the phone the user shared from their Zalo account (Zalo-verified), kept in Text.
            var text = name switch { "user_send_text" => Str(message, "text"), "user_submit_info" => Str(Obj(root, "info"), "phone"), _ => null };
            if (text is { Length: > 2000 }) text = text[..2000];
            return new(name.Length <= 60 ? name : name[..60], ZaloOaChatText.UserId(user) ? user : null, Str(message, "msg_id") is { Length: > 0 and <= 80 } id ? id : null, text, app, ts);
        }
        catch (JsonException) { return null; }
    }
}

/// <summary>An open order of a company sharing T.A's OA, with what the chat needs.</summary>
public sealed record ZaloOaOrder(Guid OrderId, Guid CustomerId, string OrderNo, string CompanyName, decimal Amount, decimal PaidAmount, string? Token, string? BuyerPhone);

public sealed record ZaloOaPendingEvent(long Id, string EventName, string? UserId, string? Text, DateTime ReceivedAtUtc);

/// <summary>dbo.ZaloOaEvents / ZaloOaUsers / ZaloOaOrderSends (migration 083) and the order reads of the chat.</summary>
public interface IZaloOaChatStore
{
    /// <summary>Stores a webhook event; false when the same Zalo message was stored already (Zalo retries).</summary>
    Task<bool> AddEventAsync(ZaloOaEvent e, CancellationToken ct = default);
    Task<IReadOnlyList<ZaloOaPendingEvent>> PendingEventsAsync(int max, CancellationToken ct = default);
    Task MarkEventAsync(long id, string result, CancellationToken ct = default);
    Task TouchUserAsync(string userId, DateTime atUtc, CancellationToken ct = default);
    /// <summary>True when the share-phone card was sent to this user since <paramref name="sinceUtc"/>.</summary>
    Task<bool> AskedSinceAsync(string userId, DateTime sinceUtc, CancellationToken ct = default);
    /// <summary>The phone (0912345678) a Zalo user shared from their account; null when they have not.</summary>
    Task<string?> UserPhoneAsync(string userId, CancellationToken ct = default);
    Task LinkUserAsync(string userId, string phone, DateTime atUtc, CancellationToken ct = default);
    /// <summary>Forgets the phone of a user who stopped following the OA.</summary>
    Task UnlinkUserAsync(string userId, CancellationToken ct = default);
    /// <summary>True when a Zalo user who follows the OA shared this phone (0912345678 or 84912345678).</summary>
    Task<bool> PhoneLinkedAsync(string phone, CancellationToken ct = default);
    /// <summary>Open orders (awaiting or partly paid) with this number of the companies with these tax codes; the page token is created when missing.</summary>
    Task<IReadOnlyList<ZaloOaOrder>> OpenOrdersAsync(string orderNo, IReadOnlySet<string> taxCodes, CancellationToken ct = default);
    /// <summary>Open orders of those companies with a QR, made or changed since <paramref name="sinceUtc"/>, with a buyer phone, whose QR was not sent to a chat.</summary>
    Task<IReadOnlyList<ZaloOaOrder>> NewOrdersAsync(DateTime sinceUtc, IReadOnlySet<string> taxCodes, CancellationToken ct = default);
    /// <summary>Linked Zalo users that interacted since <paramref name="sinceUtc"/>: phone (0912345678) → user id, the latest interaction wins.</summary>
    Task<IReadOnlyDictionary<string, string>> ChatUsersAsync(DateTime sinceUtc, CancellationToken ct = default);
    /// <summary>Records that the order's QR went to a chat; false when it was recorded already (sent once only).</summary>
    Task<bool> MarkOrderSentAsync(Guid orderId, string userId, string result, CancellationToken ct = default);
}

public sealed class SqlZaloOaChatStore(IConfiguration configuration) : IZaloOaChatStore
{
    private async Task<SqlConnection> Open(CancellationToken ct)
    {
        var cn = new SqlConnection(configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Configure Database__ConnectionString"));
        await cn.OpenAsync(ct);
        return cn;
    }

    private static SqlCommand Command(SqlConnection cn, string sql, params (string Name, object? Value)[] args)
    {
        var cmd = new SqlCommand(sql, cn);
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return cmd;
    }

    public async Task<bool> AddEventAsync(ZaloOaEvent e, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, """
IF @m IS NOT NULL AND EXISTS (SELECT 1 FROM dbo.ZaloOaEvents WHERE MessageId=@m) SELECT 0;
ELSE BEGIN INSERT dbo.ZaloOaEvents(EventName,UserId,MessageId,Text) VALUES(@n,@u,@m,@t); SELECT 1; END
""", ("@n", e.EventName), ("@u", e.UserId), ("@m", e.MessageId), ("@t", e.Text));
        try { return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) == 1; }
        catch (SqlException ex) when (ex.Number is 2601 or 2627) { return false; }   // the same message arriving twice at once
    }

    public async Task<IReadOnlyList<ZaloOaPendingEvent>> PendingEventsAsync(int max, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, "SELECT TOP (@max) Id,EventName,UserId,Text,ReceivedAt FROM dbo.ZaloOaEvents WHERE ProcessedAt IS NULL ORDER BY Id", ("@max", max));
        var list = new List<ZaloOaPendingEvent>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            list.Add(new(r.GetInt64(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3), DateTime.SpecifyKind(r.GetDateTime(4), DateTimeKind.Utc)));
        return list;
    }

    public async Task MarkEventAsync(long id, string result, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, "UPDATE dbo.ZaloOaEvents SET ProcessedAt=SYSUTCDATETIME(),Result=@r WHERE Id=@id", ("@id", id), ("@r", result.Length <= 500 ? result : result[..500]));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task TouchUserAsync(string userId, DateTime atUtc, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, """
UPDATE dbo.ZaloOaUsers SET LastInteractionAt=CASE WHEN LastInteractionAt>@at THEN LastInteractionAt ELSE @at END WHERE UserId=@u;
IF @@ROWCOUNT=0 INSERT dbo.ZaloOaUsers(UserId,LastInteractionAt) VALUES(@u,@at);
""", ("@u", userId), ("@at", atUtc));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task UnlinkUserAsync(string userId, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, "UPDATE dbo.ZaloOaUsers SET Phone=NULL,LinkedAt=NULL WHERE UserId=@u", ("@u", userId));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<bool> PhoneLinkedAsync(string phone, CancellationToken ct = default)
    {
        if (NotificationCatalog.ZaloPhone(phone) is not string normalized) return false;
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, "SELECT CASE WHEN EXISTS (SELECT 1 FROM dbo.ZaloOaUsers WHERE Phone=@p) THEN 1 ELSE 0 END", ("@p", TemporaryPasswordZns.LocalPhone(normalized)));
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) == 1;
    }

    public async Task<bool> AskedSinceAsync(string userId, DateTime sinceUtc, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, "SELECT CASE WHEN EXISTS (SELECT 1 FROM dbo.ZaloOaEvents WHERE UserId=@u AND Result=@r AND ProcessedAt>=@since) THEN 1 ELSE 0 END",
            ("@u", userId), ("@r", ZaloOaChatText.AskedResult), ("@since", sinceUtc));
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) == 1;
    }

    public async Task<string?> UserPhoneAsync(string userId, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, "SELECT Phone FROM dbo.ZaloOaUsers WHERE UserId=@u", ("@u", userId));
        return await cmd.ExecuteScalarAsync(ct) as string;
    }

    public async Task LinkUserAsync(string userId, string phone, DateTime atUtc, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, """
UPDATE dbo.ZaloOaUsers SET Phone=@p,LinkedAt=@at WHERE UserId=@u;
IF @@ROWCOUNT=0 INSERT dbo.ZaloOaUsers(UserId,Phone,LastInteractionAt,LinkedAt) VALUES(@u,@p,@at,@at);
""", ("@u", userId), ("@p", phone), ("@at", atUtc));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private const string OrderColumns = "o.Id,o.CustomerId,o.OrderNo,c.Name,o.Amount,o.PaidAmount,o.PublicToken,b.Phone";
    private const string OrderJoins = """
FROM dbo.CustomerOrders o
JOIN dbo.Customers c ON c.Id=o.CustomerId AND c.IsDeleted=0 AND c.IsActive=1
LEFT JOIN dbo.CustomerBuyers b ON b.Id=o.ContactId AND b.CustomerId=o.CustomerId
""";

    private static string TaxFilter(IReadOnlySet<string> taxCodes, List<(string, object?)> args)
    {
        var names = new List<string>();
        foreach (var (code, i) in taxCodes.Select((c, i) => (c, i)))
        {
            names.Add("@tax" + i);
            args.Add(("@tax" + i, code));
        }
        return "c.TaxCode IN (" + string.Join(",", names) + ")";
    }

    private static async Task<List<ZaloOaOrder>> ReadOrders(SqlCommand cmd, CancellationToken ct)
    {
        var list = new List<ZaloOaOrder>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            list.Add(new(r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3), r.GetDecimal(4), r.GetDecimal(5), r.IsDBNull(6) ? null : r.GetString(6), r.IsDBNull(7) ? null : r.GetString(7)));
        return list;
    }

    public async Task<IReadOnlyList<ZaloOaOrder>> OpenOrdersAsync(string orderNo, IReadOnlySet<string> taxCodes, CancellationToken ct = default)
    {
        if (taxCodes.Count == 0) return [];
        var args = new List<(string, object?)> { ("@no", orderNo) };
        var filter = TaxFilter(taxCodes, args);
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, $"SELECT TOP (5) {OrderColumns} {OrderJoins} WHERE o.OrderNo=@no AND o.Status IN ('AWAITING_PAYMENT','PARTIALLY_PAID') AND {filter} ORDER BY o.CreatedAt DESC", [.. args]);
        var orders = await ReadOrders(cmd, ct);
        for (var i = 0; i < orders.Count; i++)
            if (orders[i].Token is null) orders[i] = orders[i] with { Token = await TokenAsync(cn, orders[i], ct) };
        return orders;
    }

    public async Task<IReadOnlyList<ZaloOaOrder>> NewOrdersAsync(DateTime sinceUtc, IReadOnlySet<string> taxCodes, CancellationToken ct = default)
    {
        if (taxCodes.Count == 0) return [];
        var args = new List<(string, object?)> { ("@since", sinceUtc) };
        var filter = TaxFilter(taxCodes, args);
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, $"""
SELECT TOP (50) {OrderColumns} {OrderJoins}
WHERE o.Status IN ('AWAITING_PAYMENT','PARTIALLY_PAID') AND o.QrPayload IS NOT NULL AND ISNULL(o.UpdatedAt,o.CreatedAt)>=@since
  AND b.Phone IS NOT NULL AND {filter} AND NOT EXISTS (SELECT 1 FROM dbo.ZaloOaOrderSends s WHERE s.OrderId=o.Id)
ORDER BY o.CreatedAt
""", [.. args]);
        var orders = await ReadOrders(cmd, ct);
        for (var i = 0; i < orders.Count; i++)
            if (orders[i].Token is null) orders[i] = orders[i] with { Token = await TokenAsync(cn, orders[i], ct) };
        return orders;
    }

    /// <summary>The order's payment-page token, created as the portal does when the seller has not opened the page yet.</summary>
    private static async Task<string?> TokenAsync(SqlConnection cn, ZaloOaOrder o, CancellationToken ct)
    {
        await using var cmd = Command(cn, """
UPDATE dbo.CustomerOrders SET PublicToken=@t WHERE CustomerId=@c AND Id=@o AND PublicToken IS NULL;
SELECT PublicToken FROM dbo.CustomerOrders WHERE CustomerId=@c AND Id=@o;
""", ("@c", o.CustomerId), ("@o", o.OrderId), ("@t", Base64Url(RandomNumberGenerator.GetBytes(24))));
        return await cmd.ExecuteScalarAsync(ct) as string;
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public async Task<IReadOnlyDictionary<string, string>> ChatUsersAsync(DateTime sinceUtc, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, "SELECT Phone,UserId FROM dbo.ZaloOaUsers WHERE Phone IS NOT NULL AND LastInteractionAt>=@since ORDER BY LastInteractionAt", ("@since", sinceUtc));
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) map[r.GetString(0)] = r.GetString(1);
        return map;
    }

    public async Task<bool> MarkOrderSentAsync(Guid orderId, string userId, string result, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, """
IF EXISTS (SELECT 1 FROM dbo.ZaloOaOrderSends WHERE OrderId=@o) SELECT 0;
ELSE BEGIN INSERT dbo.ZaloOaOrderSends(OrderId,UserId,Result) VALUES(@o,@u,@r); SELECT 1; END
""", ("@o", orderId), ("@u", userId), ("@r", result.Length <= 500 ? result : result[..500]));
        try { return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) == 1; }
        catch (SqlException ex) when (ex.Number is 2601 or 2627) { return false; }
    }
}

/// <summary>T.A's SYSTEM Zalo OA as the chat uses it: on, App ID, OA Secret Key, the shared companies, the verification code.</summary>
public sealed record ZaloOaChatSettings(NotificationChannel Channel, string AppId, string? OaSecretKey, IReadOnlySet<string> TaxCodes, string? Verifier);

/// <summary>Receives the OA webhook and answers the buyers (see the top of this file).</summary>
public sealed class ZaloOaChat(INotificationStore store, ISecretProtector protector, INotificationTransport transport, IZaloOaChatStore chats, TimeProvider clock,
    IConfiguration configuration, ILogger<ZaloOaChat> logger)
{
    public const string DefaultPayBaseUrl = "https://hoadon.tuvangiaiphapta.vn";
    /// <summary>New orders are looked at this far back (a worker that was down catches up without sending old orders).</summary>
    public static readonly TimeSpan NewOrderWindow = TimeSpan.FromHours(2);

    private string PayBaseUrl => (configuration["CustomerPortal:PublicBaseUrl"] is { Length: > 0 } u ? u : DefaultPayBaseUrl).TrimEnd('/');

    public string PayUrl(string token) => $"{PayBaseUrl}/pay/{Uri.EscapeDataString(token)}";
    public string QrUrl(string token) => $"{PayUrl(token)}/qr.png";

    public async Task<ZaloOaChatSettings?> SettingsAsync(CancellationToken ct = default)
    {
        var c = (await store.ChannelsAsync(NotificationScope.System, null, ct)).FirstOrDefault(x => x.Channel == NotificationChannelKind.ZaloOa && x.IsEnabled);
        if (c is null || c.Settings.GetValueOrDefault("appId") is not { Length: > 0 } appId) return null;
        var secrets = protector.Unprotect((await store.SecretAsync(NotificationScope.System, null, NotificationChannelKind.ZaloOa, ct))?.Secret);
        var verifier = c.Settings.GetValueOrDefault("zaloVerifier")?.Trim();
        return new(c, appId.Trim(), secrets.GetValueOrDefault("oaSecretKey") is { Length: > 0 } k ? k : null,
            NotificationCatalog.TaxCodes(c.Settings.GetValueOrDefault("sharedTaxCodes")) ?? new HashSet<string>(),
            ZaloOaChatText.Verifier(verifier) ? verifier : null);
    }

    /// <summary>
    /// The webhook. Always 200: Zalo saves the webhook URL only after a test POST gets 200, and it shows the OA Secret Key only
    /// after that, so a request that cannot be verified (no key yet, not an OA event, bad signature) is acknowledged and dropped:
    /// nothing is stored or answered. Returns whether the event was accepted.
    /// </summary>
    public async Task<bool> ReceiveAsync(string body, string? signature, CancellationToken ct = default)
    {
        if (await SettingsAsync(ct) is not { OaSecretKey: string key } settings)
        {
            logger.LogWarning("ZALO_OA_WEBHOOK_IGNORED reason=no-oa-secret-key");
            return false;
        }
        if (ZaloOaEvent.Parse(body) is not { } e) return false;
        if (e.AppId != settings.AppId || !ZaloOaSignature.Verify(e.AppId, body, e.Timestamp, key, signature))
        {
            logger.LogWarning("ZALO_OA_WEBHOOK_REJECTED event={Event}", e.EventName);
            return false;
        }
        if (e.UserId is null) return true;   // OA-side or anonymous events: nothing to answer
        await chats.AddEventAsync(e, ct);
        return true;
    }

    /// <summary>Answers the stored events and sends the new orders' QR to linked chats; returns how many messages were sent.</summary>
    public async Task<int> ProcessAsync(CancellationToken ct = default)
    {
        var pending = await chats.PendingEventsAsync(20, ct);
        var settings = await SettingsAsync(ct);
        var sent = 0;
        foreach (var e in pending)
        {
            string result;
            try { (result, var ok) = await HandleAsync(settings, e, ct); if (ok) sent++; }
            catch (Exception ex) when (ex is not OperationCanceledException) { result = "Lỗi: " + ex.GetType().Name; logger.LogWarning(ex, "ZALO_OA_EVENT_FAILED id={Id}", e.Id); }
            await chats.MarkEventAsync(e.Id, result, ct);
        }
        if (settings is not null) sent += await SendNewOrdersAsync(settings, ct);
        return sent;
    }

    private async Task<(string Result, bool Sent)> HandleAsync(ZaloOaChatSettings? settings, ZaloOaPendingEvent e, CancellationToken ct)
    {
        if (e.UserId is not string user) return ("Không có người dùng", false);
        // Every user_* event and a follow open (or reopen) the 7-day chat window.
        // (Not user_received_message / user_seen_message: receipts of the OA's own messages are no interaction for Zalo.)
        if (ZaloOaChatText.Interaction(e.EventName)) await chats.TouchUserAsync(user, e.ReceivedAtUtc, ct);
        // Stopped following: the phone is no longer linked (Hóa đơn tự động shows "Quan tâm Zalo OA" as not done again).
        if (e.EventName == "unfollow")
        {
            await chats.UnlinkUserAsync(user, ct);
            return ("Đã bỏ liên kết số điện thoại", false);
        }
        if (settings is null) return ("Kênh Zalo OA hệ thống đang tắt", false);

        // The phone shared from the user's Zalo account: link it, then send the QR of that phone's open orders of the last 7 days.
        if (e.EventName == "user_submit_info")
        {
            if (NotificationCatalog.ZaloPhone(e.Text) is not string shared) return ("Không có số điện thoại", false);
            var phone = TemporaryPasswordZns.LocalPhone(shared);
            await chats.LinkUserAsync(user, phone, e.ReceivedAtUtc, ct);
            var sentNow = await SendOrdersAsync(settings, clock.GetUtcNow().UtcDateTime - ZaloOaChatText.ChatWindow, new Dictionary<string, string> { [phone] = user }, ct);
            if (sentNow == 0 && await ReplyAsync(settings, user, ZaloOaChatText.Linked, null, ct) is string failed) return (failed, false);
            return ($"Đã liên kết số điện thoại, gửi {sentNow} mã QR", sentNow > 0);
        }

        var code = ZaloOaChatText.OrderCode(e.Text);
        // Not linked yet (operator 2026-12-01: a buyer's first message after signing up has no order code): following the OA or
        // any message brings the "share your Zalo phone" card, once per 7 days (again at once when an order code is named), so
        // T.A's consultation chats are not flooded. The code itself is never trusted.
        if (await chats.UserPhoneAsync(user, ct) is not string linked)
        {
            if (!(e.EventName == "follow" || e.EventName.StartsWith("user_send_", StringComparison.Ordinal))) return ("Đã ghi nhận sự kiện", false);
            if (code is null && await chats.AskedSinceAsync(user, clock.GetUtcNow().UtcDateTime - ZaloOaChatText.ChatWindow, ct)) return ("Đã ghi nhận tương tác", false);
            return (await AskPhoneAsync(settings, user, ct) ?? ZaloOaChatText.AskedResult, false);
        }
        if (code is null) return ("Đã ghi nhận tương tác", false);
        var order = (await chats.OpenOrdersAsync(code, settings.TaxCodes, ct))
            .FirstOrDefault(o => NotificationCatalog.ZaloPhone(o.BuyerPhone) is string p && TemporaryPasswordZns.LocalPhone(p) == linked);
        if (order?.Token is null) return (await ReplyAsync(settings, user, ZaloOaChatText.NotFound, null, ct) ?? $"Không có đơn {code} của số đã liên kết", false);
        var error = await ReplyAsync(settings, user, ZaloOaChatText.QrCaption(order, PayUrl(order.Token)), QrUrl(order.Token), ct);
        if (error is null) await chats.MarkOrderSentAsync(order.OrderId, user, "Trả lời mã đơn", ct);
        return (error ?? $"Đã gửi QR đơn {code}", error is null);
    }

    private async Task<string?> AskPhoneAsync(ZaloOaChatSettings settings, string userId, CancellationToken ct)
    {
        var secret = await store.SecretAsync(NotificationScope.System, null, NotificationChannelKind.ZaloOa, ct);
        var result = await transport.RequestZaloUserInfoAsync(settings.Channel, protector.Unprotect(secret?.Secret), userId, ZaloOaChatText.AskTitle, ZaloOaChatText.AskSubtitle,
            $"{PayBaseUrl}/images/og-share.png", ct);
        await SaveTokensAsync(result, secret, ct);
        return result.Ok ? null : result.Error ?? "Gửi yêu cầu chia sẻ số điện thoại thất bại";
    }

    private async Task<int> SendNewOrdersAsync(ZaloOaChatSettings settings, CancellationToken ct)
    {
        if (settings.TaxCodes.Count == 0) return 0;
        var now = clock.GetUtcNow().UtcDateTime;
        var users = await chats.ChatUsersAsync(now - ZaloOaChatText.ChatWindow + TimeSpan.FromMinutes(5), ct);
        return users.Count == 0 ? 0 : await SendOrdersAsync(settings, now - NewOrderWindow, users, ct);
    }

    /// <summary>The QR of each open order since <paramref name="sinceUtc"/> whose buyer phone is linked to a chat (phone → user), once per order.</summary>
    private async Task<int> SendOrdersAsync(ZaloOaChatSettings settings, DateTime sinceUtc, IReadOnlyDictionary<string, string> users, CancellationToken ct)
    {
        if (settings.TaxCodes.Count == 0) return 0;
        var sent = 0;
        foreach (var o in await chats.NewOrdersAsync(sinceUtc, settings.TaxCodes, ct))
        {
            if (o.Token is null || NotificationCatalog.ZaloPhone(o.BuyerPhone) is not string phone || !users.TryGetValue(TemporaryPasswordZns.LocalPhone(phone), out var user)) continue;
            // Claimed before sending: a second worker or a restart never sends the same order twice.
            if (!await chats.MarkOrderSentAsync(o.OrderId, user, "Đang gửi", ct)) continue;
            var error = await ReplyAsync(settings, user, ZaloOaChatText.QrCaption(o, PayUrl(o.Token)), QrUrl(o.Token), ct);
            if (error is null) sent++;
            else logger.LogWarning("ZALO_OA_ORDER_QR_FAILED order={Order} error={Error}", o.OrderId, error);
        }
        return sent;
    }

    private async Task SaveTokensAsync(SendResult result, (byte[]? Secret, int Version)? secret, CancellationToken ct)
    {
        if (result.Secrets is { } fresh && secret is { } s)
            await store.ReplaceSecretAsync(NotificationScope.System, null, NotificationChannelKind.ZaloOa, s.Version, protector.Protect(fresh), ct);
    }

    /// <summary>One chat message through T.A's OA; refreshed tokens saved on the SYSTEM row. Null when sent, else the reason.</summary>
    private async Task<string?> ReplyAsync(ZaloOaChatSettings settings, string userId, string text, string? imageUrl, CancellationToken ct)
    {
        var secret = await store.SecretAsync(NotificationScope.System, null, NotificationChannelKind.ZaloOa, ct);
        var result = await transport.SendZaloChatAsync(settings.Channel, protector.Unprotect(secret?.Secret), userId, text, imageUrl, ct);
        await SaveTokensAsync(result, secret, ct);
        return result.Ok ? null : result.Error ?? "Gửi tin Zalo OA thất bại";
    }
}

public sealed class ZaloOaChatWorker(IServiceScopeFactory scopes, ILogger<ZaloOaChatWorker> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<ZaloOaChat>().ProcessAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "ZALO_OA_CHAT_WORKER_ERROR"); }
            try { await Task.Delay(Interval, stoppingToken); } catch (OperationCanceledException) { break; }
        }
    }
}

public static class ZaloOaChatEndpoints
{
    public const string WebhookPath = "/zalo/oa";
    public const int MaxBodyBytes = 64 * 1024;

    /// <summary>The chat services and worker (the webhook site, with a database).</summary>
    public static IServiceCollection AddZaloOaChat(this IServiceCollection services)
    {
        Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddScoped<IZaloOaChatStore, SqlZaloOaChatStore>(services);
        services.AddScoped<ZaloOaChat>();
        services.AddHostedService<ZaloOaChatWorker>();
        return services;
    }

    /// <summary>POST /zalo/oa (Zalo's webhook, signature-checked) and GET /zalo_verifier&lt;code&gt;.html (domain verification).</summary>
    public static IEndpointRouteBuilder MapZaloOaChat(this IEndpointRouteBuilder app)
    {
        app.MapPost(WebhookPath, (Delegate)(async (HttpContext http) =>
        {
            if (http.Request.ContentLength > MaxBodyBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            string body;
            using (var reader = new StreamReader(http.Request.Body, Encoding.UTF8))
            {
                var buffer = new char[MaxBodyBytes + 1];
                var read = await reader.ReadBlockAsync(buffer, http.RequestAborted);
                if (read > MaxBodyBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
                body = new string(buffer, 0, read);
            }
            // 200 even when nothing can be stored (no database here, no key yet): Zalo's URL check needs it; see ReceiveAsync.
            if (http.RequestServices.GetService<ZaloOaChat>() is { } chat)
                await chat.ReceiveAsync(body, http.Request.Headers["X-ZEvent-Signature"].ToString(), http.RequestAborted);
            return Results.Ok();
        })).AllowAnonymous();
        app.MapGet("/{file:regex(^zalo_verifier[[A-Za-z0-9_-]]{{1,100}}\\.html$)}", (Delegate)(async (HttpContext http, string file) =>
        {
            var chat = http.RequestServices.GetService<ZaloOaChat>();
            var code = file["zalo_verifier".Length..^".html".Length];
            if (chat is null || await chat.SettingsAsync(http.RequestAborted) is not { Verifier: string expected } || !string.Equals(code, expected, StringComparison.Ordinal))
                return Results.NotFound();
            return Results.Content(ZaloOaChatText.VerifierPage(expected), "text/html; charset=utf-8");
        })).AllowAnonymous();
        return app;
    }
}
