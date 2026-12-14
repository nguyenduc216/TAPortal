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
//   1. a user who follows the OA or sends anything is invited, once, to send the phone of their Zalo account; Zalo (ZNS)
//      delivers a one-time code to that phone and the code sent back links it. Order codes are sequential and guessable, so a
//      Zalo user is linked only to a phone it proved, never to the phone of an order someone names;
//   2. once linked, the open orders of that phone are sent as QR pictures, a code is answered only for an order of that phone,
//      and later orders for that phone go to the chat, while the 7 days last.
// The webhook (POST /zalo/oa on the webhook site) checks Zalo's signature with the OA Secret Key, stores the event and answers
// 200 at once; the worker answers the buyer. Other messages (T.A's own consultation chats) are left to the OA's staff.
// Operator 2026-12-02 (fewer steps): a signed-in user of Hóa đơn tự động gets a link code (HD-7K3Q9P) on the overview and
// sends it to the OA; the code was issued for the account's phone, so it links that phone at once (no phone, no ZNS).
// Operator 2026-12-05 (any company): a company with its own Zalo OA on Hóa đơn tự động (App ID, OA Secret Key, Webhook URL
// https://webhook.hoadontudong.vn/zalo/oa) gets the same flow on its OA: the webhook finds the OA by app_id, the welcome
// names the company, XM<phone> + ZNS code verify the phone (the company's OTP template, else T.A's), then the link to that
// company's storefront. Its followers are kept apart (ZaloOaUsers.CustomerId): T.A's OA never writes to them.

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

    // Operator 2026-12-03: links are buttons under the message (ZaloOaButton); the text names them, WithLinks adds the
    // addresses when Zalo refuses the buttons.
    public static string QrCaption(ZaloOaOrder o) =>
        $"Mã QR thanh toán đơn hàng {o.OrderNo} của {o.CompanyName}.\nSố tiền cần thanh toán: {Money(Math.Max(0, o.Amount - o.PaidAmount))}.\n" +
        "Quét mã bằng ứng dụng ngân hàng để thanh toán được xác nhận tự động, hoặc bấm \"Mở trang thanh toán\".";

    /// <summary>The message with each button's address written out: sent when Zalo refuses buttons, and kept in the order history.</summary>
    public static string WithLinks(string text, IReadOnlyList<ZaloOaButton> buttons) =>
        buttons.Count == 0 ? text : text + "\n\n" + string.Join("\n", buttons.Select(b => $"{b.Title}: {b.Url}"));

    /// <summary>Operator 2026-12-02: once the order's e-invoice is issued, its number, lookup code and the "Xem hóa đơn" link.</summary>
    public static string InvoiceCaption(ZaloOaInvoice i) =>
        $"Hóa đơn điện tử đơn hàng {i.OrderNo} của {i.CompanyName} đã được xuất.\n" +
        (i.InvoiceNumber is { Length: > 0 } no ? $"Số hóa đơn: {no}\n" : "") +
        (i.IssuedAtUtc is DateTime at ? $"Ngày xuất: {at.AddHours(7).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}\n" : "") +
        $"Tổng tiền: {Money(i.Amount)}\n" +
        (i.LookupCode is { Length: > 0 } code ? $"Mã tra cứu: {code}\n" : "") +
        "Bấm \"Xem hóa đơn\" để xem ngay, không cần nhập mã tra cứu.";

    /// <summary>
    /// INVOICE-DRAFT-CONFIRM (operator 2026-12-09): a draft made on purpose is shown to the buyer first, to confirm before it is
    /// signed; <paramref name="reminder"/>: the one reminder a day later when the buyer has not answered.
    /// </summary>
    public static string DraftCaption(ZaloOaInvoice i, bool reminder) =>
        (reminder ? "Nhắc lại: " : "") +
        $"Hóa đơn nháp đơn hàng {i.OrderNo} của {i.CompanyName} đang chờ quý khách xác nhận.\n" +
        $"Tổng tiền: {Money(i.Amount)}\n" +
        "Bấm \"Xem hóa đơn\" để kiểm tra thông tin, rồi bấm \"Xác nhận hóa đơn chính xác\" để hóa đơn được ký và phát hành (hoặc báo cho người bán nếu thông tin chưa đúng).\n" +
        $"Sau {TAPortal.Integrations.Tingee.InvoiceBuyerChecks.Deadline.TotalDays:0} ngày chưa xác nhận, hóa đơn được tự động phát hành.";

    public const string NotFound = "Không tìm thấy đơn hàng đang chờ thanh toán với mã này cho số điện thoại Zalo của bạn. Vui lòng kiểm tra lại mã đơn, hoặc mở đường dẫn thanh toán trong tin nhắn người bán gửi.";
    /// <summary>The event result recorded when the share-phone card was sent (also how "asked in the last 7 days" is found).</summary>
    public const string AskedResult = "Đã gửi yêu cầu chia sẻ số điện thoại";
    public const string AskTitle = "Nhận thông báo từ Hóa đơn tự động qua Zalo";
    // Operator 2026-12-02: someone who finds the OA on Zalo (not from the website) must learn here where the link code comes
    // from and that the Zalo phone works too; one syntax, HD-…, for both.
    // Operator 2026-12-03 (brochure with the OA QR): the welcome is step 1 of trying T.A's services by oneself: verify the
    // Zalo phone; then step 2 lists the choices (MenuText). One syntax, HD-…, as before.
    // Operator 2026-12-05: the phone is sent as XM + phone written together (XM0912345678), no dash to switch keyboards for;
    // any message with a phone number still works (XM-0912…, HD-0912…, the bare number).
    public const string AskText =
        "Cảm ơn bạn đã quan tâm Zalo OA Tư vấn giải pháp T.A!\n\n" +
        "Để trải nghiệm hệ sinh thái của T.A (Hóa đơn tự động: thu tiền bằng QR, tự xuất hóa đơn điện tử, báo qua Zalo), " +
        "và nhận thông báo, mã QR thanh toán, hóa đơn điện tử qua Zalo, vui lòng xác thực số điện thoại:\n\n" +
        "BƯỚC 1 - XÁC THỰC SỐ ĐIỆN THOẠI\n" +
        "1. Nhắn vào đây: XM + số điện thoại Zalo của bạn (viết liền), ví dụ: XM0912345678\n" +
        "2. Hệ thống gửi mã xác minh 6 số qua Zalo tới số đó\n" +
        "3. Nhắn lại 6 số đó vào đây\n\n" +
        "Đã có tài khoản Hóa đơn tự động? Nhắn mã liên kết HD-XXXXXX ở trang Tổng quan (https://app.hoadontudong.vn) để liên kết ngay.";

    /// <summary>Operator 2026-12-05: the welcome on a company's own OA (its name, no T.A ecosystem, no account link code).</summary>
    public static string CompanyAskText(string company) =>
        $"Cảm ơn bạn đã quan tâm Zalo OA {(company.Trim() is { Length: > 0 } n ? n : "của chúng tôi")}!\n\n" +
        "Để đặt mua sản phẩm, dịch vụ và nhận mã QR thanh toán, hóa đơn điện tử qua Zalo, vui lòng xác thực số điện thoại:\n\n" +
        "BƯỚC 1 - XÁC THỰC SỐ ĐIỆN THOẠI\n" +
        "1. Nhắn vào đây: XM + số điện thoại Zalo của bạn (viết liền), ví dụ: XM0912345678\n" +
        "2. Hệ thống gửi mã xác minh 6 số qua Zalo tới số đó\n" +
        "3. Nhắn lại 6 số đó vào đây";

    public const string PackageGroup = "Gói sử dụng Hóa đơn tự động";
    public const string ConsultingGroup = "Gói tư vấn kế toán - thuế";

    /// <summary>
    /// Step 2 (operator 2026-12-03): T.A's products with their sale page on, in two groups numbered on: the Hóa đơn tự động
    /// packages (buying one also opens the account, so there is no separate sign-up line) and the other services. One message
    /// per group, each with its buttons (Zalo shows at most 5 per message).
    /// </summary>
    public static IReadOnlyList<string> MenuTexts(string phone, IReadOnlyList<(string Label, bool Package)> products)
    {
        var texts = new List<string>();
        var head = $"Đã xác thực số {Mask(phone)}. Các thông báo, mã QR thanh toán và hóa đơn điện tử sẽ được gửi tại đây.\n\n" +
            "BƯỚC 2 - CHỌN GÓI DỊCH VỤ BẠN QUAN TÂM (bấm nút bên dưới hoặc nhắn số):";
        var n = 0;
        foreach (var (title, package) in new[] { (PackageGroup, true), (ConsultingGroup, false) })
        {
            var group = products.Where(p => p.Package == package).ToList();
            if (group.Count == 0) continue;
            var text = (texts.Count == 0 ? head + "\n\n" : "") + title + ":\n" + string.Join("\n", group.Select(p => $"{++n}. {p.Label}"));
            texts.Add(text);
        }
        if (texts.Count == 0) texts.Add(head + "\n\nHiện chưa có gói dịch vụ nào. Vui lòng quay lại sau.");
        texts[^1] += "\n\nNhắn MENU để xem lại danh sách này.";
        return texts;
    }

    /// <summary>
    /// Step 2 (operator 2026-12-05): instead of listing products, the link to the storefront of the company (companies) sharing
    /// the OA; the buyer orders there as on any visit. The buttons carry the verified phone.
    /// </summary>
    public static string StoreText(string phone, IReadOnlyList<string> stores) =>
        $"Đã xác thực số {Mask(phone)}. Các thông báo, mã QR thanh toán và hóa đơn điện tử sẽ được gửi tại đây.\n\n" +
        "BƯỚC 2 - XEM GIAN HÀNG VÀ ĐẶT MUA\n" +
        (stores.Count == 1
            ? $"Bấm \"Xem gian hàng\" bên dưới để xem sản phẩm, dịch vụ của {stores[0]} và đặt mua, thanh toán bằng mã QR ngay trên trang."
            : "Bấm nút gian hàng bên dưới để xem sản phẩm, dịch vụ và đặt mua, thanh toán bằng mã QR ngay trên trang:\n" + string.Join("\n", stores.Select((s, i) => $"{i + 1}. {s}"))) +
        "\n\nNhắn MENU để nhận lại đường link gian hàng.";

    /// <summary>The single-message text of the whole menu (tests and logs).</summary>
    public static string MenuText(string phone, IReadOnlyList<(string Label, bool Package)> products) => string.Join("\n\n", MenuTexts(phone, products));

    /// <summary>The choice a linked user typed: 0 for MENU, 1.. for a line of the menu; null otherwise.</summary>
    public static int? MenuChoice(string? text)
    {
        var t = (text ?? "").Trim().TrimEnd('.').ToUpperInvariant();
        if (t is "MENU" or "BAT DAU" or "BẮT ĐẦU" || IsHelpRequest(text)) return 0;
        return t.Length is 1 or 2 && int.TryParse(t, out var n) && n is >= 1 and <= 9 ? n : null;
    }

    private static readonly string[] HelpWords = ["ho tro", "tu van", "xin chao"];

    /// <summary>
    /// Operator 2026-12-03: a message with "hỗ trợ", "tư vấn" or "xin chào" (with or without diacritics) opens the consultation
    /// again: the step-2 menu for a verified phone, the welcome (step 1) otherwise, at once (no 7-day pause).
    /// </summary>
    public static bool IsHelpRequest(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var decomposed = text.Replace('đ', 'd').Replace('Đ', 'D').Normalize(System.Text.NormalizationForm.FormD);
        var plain = new string(decomposed.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).Select(c => char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ').ToArray());
        plain = " " + string.Join(' ', plain.Split(' ', StringSplitOptions.RemoveEmptyEntries)) + " ";
        return HelpWords.Any(w => plain.Contains(" " + w + " ", StringComparison.Ordinal));
    }
    public const string TooManyCodes = "Bạn đã yêu cầu quá nhiều mã xác minh. Vui lòng thử lại sau 1 giờ.";
    public const string CodeNotSent = "Không gửi được mã xác minh tới số này. Vui lòng kiểm tra lại số điện thoại đăng ký Zalo của bạn.";
    public const string CodeWrong = "Mã xác minh không đúng hoặc đã hết hạn. Nhắn lại XM + số điện thoại Zalo (ví dụ XM0912345678) để nhận mã mới.";
    public static string CodeSent(string phone) =>
        $"Đã gửi mã xác minh 6 số qua Zalo tới số {Mask(phone)}. Vui lòng nhắn mã đó vào đây trong 5 phút.";
    public static string Mask(string phone) => phone.Length >= 7 ? phone[..4] + new string('*', phone.Length - 7) + phone[^3..] : phone;

    /// <summary>A phone number written in a chat message (0912345678, 0912 345 678, +84912345678); null when none.</summary>
    public static string? PhoneIn(string? text)
    {
        if (text is null) return null;
        var m = Regex.Match(text, @"(?<![0-9])(?:\+?84|0)(?:[\s.\-]?[0-9]){9}(?![0-9])");
        return m.Success ? Regex.Replace(m.Value, @"[\s.\-]", "") : null;
    }

    /// <summary>A one-time code: a message that is only 6 digits (spaces allowed).</summary>
    public static string? OtpIn(string? text) =>
        text is not null && Regex.Replace(text, @"\s", "") is { Length: 6 } digits && digits.All(char.IsAsciiDigit) ? digits : null;

    public static string CodeHash(string userId, string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(userId + ":" + code))).ToLowerInvariant();

    public static bool SameHash(string a, string b) =>
        a.Length == b.Length && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(a), Encoding.ASCII.GetBytes(b));
    /// <summary>Letters and digits that cannot be mistaken for each other (no 0/O, 1/I/L).</summary>
    public const string LinkAlphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";
    /// <summary>The user id under which link codes issued by Hóa đơn tự động are stored in dbo.ZaloOaPhoneChecks.</summary>
    public const string PortalUser = "portal";
    public static readonly TimeSpan LinkCodeLifetime = TimeSpan.FromMinutes(10);

    /// <summary>A new link code, written as HD-XXXXXX.</summary>
    public static string NewLinkCode() =>
        "HD-" + new string(Enumerable.Range(0, 6).Select(_ => LinkAlphabet[RandomNumberGenerator.GetInt32(LinkAlphabet.Length)]).ToArray());

    /// <summary>The link code in a chat text (HD-7K3Q9P, hd 7k3q9p), as HD-XXXXXX; null when none.</summary>
    public static string? LinkCodeIn(string? text)
    {
        if (text is null) return null;
        var m = Regex.Match(text, @"(?<![A-Za-z0-9])HD\s*-?\s*([A-Za-z0-9]{6})(?![A-Za-z0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!m.Success) return null;
        var code = m.Groups[1].Value.ToUpperInvariant();
        return code.All(ch => LinkAlphabet.Contains(ch)) ? "HD-" + code : null;
    }

    public const string LinkCodeWrong = "Mã liên kết không đúng hoặc đã hết hạn. Vui lòng lấy mã mới ở bước \"Quan tâm Zalo OA\" trên trang Tổng quan tại https://app.hoadontudong.vn, hoặc nhắn XM + số điện thoại Zalo (ví dụ XM0912345678).";
    /// <summary>Why "Gửi QR qua Zalo" is greyed out on an order, or what it does when it is not.</summary>
    public static string BuyerNote(ZaloOaBuyer buyer) => buyer.State switch
    {
        ZaloOaBuyerState.Open => $"Gửi ảnh mã QR vào Zalo của khách (số {buyer.Phone}) qua Zalo OA của Hóa đơn tự động.",
        ZaloOaBuyerState.Closed => "Khách đã kết nối Zalo nhưng hơn 7 ngày chưa nhắn tin với Zalo OA của Hóa đơn tự động. Zalo chỉ cho gửi khi khách đã nhắn tin hoặc quan tâm OA trong 7 ngày gần nhất: nhờ khách nhắn một tin bất kỳ vào OA.",
        ZaloOaBuyerState.NoPhone => "Khách hàng chưa có số điện thoại hoặc số Zalo. Thêm số cho khách, rồi yêu cầu khách quan tâm Zalo OA của Hóa đơn tự động và xác minh số điện thoại thì mới gửi được qua Zalo.",
        _ => "Khách chưa kết nối Zalo. Yêu cầu khách quan tâm Zalo OA của Hóa đơn tự động và xác minh số điện thoại (nhắn số vào OA rồi nhắn lại mã Zalo gửi tới) thì mới gửi được QR qua Zalo.",
    };

    /// <summary>Operator 2026-12-05: the order page note when "Gửi QR qua Zalo" sends the ZNS "Yêu cầu chuyển khoản" instead of a chat message.</summary>
    /// <summary>Operator 2026-12-10 "Chỉ gửi qua ZNS": kept in the order history when the ZNS failed and the OA chat is used instead.</summary>
    public const string ZnsFallbackNote = "Tin ZNS không gửi được: gửi tin nhắn Zalo OA thay thế (khách đã nhắn tin với OA trong 7 ngày).";

    public static string TransferZnsNote(string phone) =>
        $"Khách chưa nhắn tin với Zalo OA của Hóa đơn tự động: hệ thống gửi tin ZNS \"Yêu cầu chuyển khoản\" (mã QR và nút Chuyển khoản ngay) tới Zalo số {phone}.";

    public const string AskSubtitle = "Bấm để chia sẻ số điện thoại Zalo của bạn. Các thông báo của Hóa đơn tự động sẽ được gửi tại đây.";
    public const string Linked = "Đã ghi nhận số điện thoại Zalo của bạn. Các thông báo của Hóa đơn tự động sẽ được gửi tại đây.";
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
    /// <summary>The company whose own OA received the event; null for T.A's SYSTEM OA.</summary>
    public Guid? CustomerId { get; init; }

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

/// <summary>A product listed in step 2 of the OA onboarding (operator 2026-12-03); price including VAT.</summary>
/// <summary>Operator 2026-12-03: a button under an OA chat message that opens <see cref="Url"/> (Zalo allows 5 per message).</summary>
/// <summary>
/// An open order as the ZNS "Yêu cầu chuyển khoản" needs it (operator 2026-12-05, template 676990): the seller's tax code, the
/// buyer, the account the order's bank receives on (VA, or the notified root account) and the QR's end.
/// </summary>
public sealed record ZaloOaTransferOrder(Guid OrderId, Guid CustomerId, string OrderNo, string? TaxCode, decimal Amount, decimal PaidAmount,
    string? BuyerName, string? BuyerPhone, string? BuyerZalo, string? ReceiveAccount, DateTime? ExpiresAtUtc, string? DefaultReceiveAccount = null, string? ExtraPhones = null,
    string? Description = null)
{
    public decimal Remaining => Math.Max(0, Amount - PaidAmount);
}

/// <summary>The parameters of the ZNS "Yêu cầu chuyển khoản" template (ZBS "Mẫu yêu cầu chuyển khoản", operator 2026-12-05).</summary>
public static class TransferRequestZns
{
    /// <summary>Zalo's limits for transfer_amount: from 2.000 đ, under 500 million.</summary>
    public const decimal MinAmount = 2_000, MaxAmount = 500_000_000;
    /// <summary>A QR with no end date is shown as due this long after sending.</summary>
    public static readonly TimeSpan DefaultDue = TimeSpan.FromHours(24);

    /// <summary>The transfer content the order's payments are matched by: the order number without "-" (same rule as the QR).</summary>
    public static string TransferNote(string orderNo)
    {
        var note = new string(orderNo.Where(char.IsAsciiLetterOrDigit).ToArray());
        return note.Length <= 90 ? note : note[..90];
    }

    /// <summary>
    /// Operator 2026-12-15: what the order is for (its description, e.g. "Nghiệm thu hợp đồng gia công phần mềm số …"), for the
    /// "Nội dung" row of template 683523; "Thanh toán đơn hàng DH…" when the order has none. Zalo allows 200 characters.
    /// </summary>
    public static string PaymentContent(ZaloOaTransferOrder o)
    {
        var text = string.Join(' ', (o.Description ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (text.Length == 0) text = "Thanh toán đơn hàng " + o.OrderNo;
        return text.Length <= 200 ? text : text[..199].TrimEnd() + "…";
    }

    /// <param name="content">The template has the "Nội dung" row (payment_content), operator 2026-12-15.</param>
    public static Dictionary<string, string> Data(ZaloOaTransferOrder o, string phone, DateTime nowUtc, bool content = false)
    {
        var who = string.IsNullOrWhiteSpace(o.BuyerName) ? "Quý khách" : o.BuyerName.Trim();
        if (who.Length > 30) who = who[..30].TrimEnd();
        var due = o.ExpiresAtUtc is DateTime e && e > nowUtc ? e : nowUtc + DefaultDue;
        var data = new Dictionary<string, string>
        {
            ["customer_name"] = who,
            ["price"] = NotificationPlanner.ZnsNumber(o.Amount),
            // CURRENCY: whole đồng, digits only (Zalo fills the bank app's amount with it).
            ["transfer_amount"] = decimal.Round(o.Remaining, 0, MidpointRounding.AwayFromZero).ToString("0", System.Globalization.CultureInfo.InvariantCulture),
            ["bank_transfer_note"] = TransferNote(o.OrderNo),
            ["phone_number"] = TemporaryPasswordZns.LocalPhone(phone),
            ["order_code"] = o.OrderNo.Length <= 30 ? o.OrderNo : o.OrderNo[..30],
            ["due_date"] = due.AddHours(7).ToString("HH:mm:ss dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture),
        };
        if (content) data["payment_content"] = PaymentContent(o);
        return data;
    }

    /// <summary>What the order history shows for a sent request (no secret, the buyer already sees all of it).</summary>
    public static string Summary(string templateId, IReadOnlyDictionary<string, string> data) =>
        $"Tin ZNS \"Yêu cầu chuyển khoản\" (mẫu {templateId}): số tiền {NotificationPlanner.Number(decimal.Parse(data["transfer_amount"], System.Globalization.CultureInfo.InvariantCulture))} đ, "
        + (data.TryGetValue("payment_content", out var what) ? $"nội dung \"{what}\", " : "")
        + $"nội dung chuyển khoản {data["bank_transfer_note"]}, hạn {data["due_date"]}. Khách quét mã QR hoặc bấm Chuyển khoản ngay trong tin.";
}

public sealed record ZaloOaButton(string Title, string Url)
{
    public const int Max = 5;
}

/// <summary>SellsPackage: the product activates a Hóa đơn tự động package (step 2 lists those first, as their own group).</summary>
/// <summary>A storefront that is on, of a company sharing the OA (operator 2026-12-05).</summary>
public sealed record ZaloOaStorefront(string Name, string Slug);

public sealed record ZaloOaMenuProduct(Guid ProductId, string Name, decimal PriceWithTax, string? UnitName, string SaleToken, bool SellsPackage = false);

/// <summary>An order whose e-invoice was issued, as the chat announces it (operator 2026-12-02).</summary>
public sealed record ZaloOaInvoice(Guid OrderId, Guid CustomerId, string OrderNo, string CompanyName, string? Token, string? BuyerPhone,
    string? InvoiceNumber, string? LookupCode, DateTime? IssuedAtUtc, decimal Amount, string? BuyerName = null, string? BuyerZalo = null, string? ExtraPhones = null);

/// <summary>INVOICE-DRAFT-CONFIRM: a draft waiting for the buyer, to announce (IssuedAtUtc: when the draft was made) or, a day later, to remind once.</summary>
public sealed record ZaloOaDraftInvoice(ZaloOaInvoice Invoice, bool Reminder);

/// <summary>
/// Operator 2026-12-09: a buyer can have more Zalo numbers that also get the payment request or the e-invoice link (ZNS),
/// stored per kind as "0912345678, 0987654321" (dbo.CustomerBuyers.ZaloPaymentPhones / ZaloInvoicePhones).
/// </summary>
public static class ZaloExtraPhones
{
    public const int Max = 5;

    /// <summary>The numbers in ZNS form (84912345678), each once, at most <see cref="Max"/>.</summary>
    public static IReadOnlyList<string> Parse(string? stored) =>
        (stored ?? "").Split([',', ';', '\n', '/'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(NotificationCatalog.ZaloPhone).Where(p => p is not null).Cast<string>().Distinct().Take(Max).ToList();

    /// <summary>What a form typed, as stored ("0912345678, 0987654321"; null when empty), or why it cannot be saved.</summary>
    public static (string? Stored, string? Error) Normalize(string? typed)
    {
        var parts = (typed ?? "").Split([',', ';', '\n', '/'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var list = new List<string>();
        foreach (var part in parts)
        {
            if (NotificationCatalog.ZaloPhone(part) is not string phone) return (null, $"\"{part}\" không phải số điện thoại di động (ví dụ 0912345678).");
            var local = TemporaryPasswordZns.LocalPhone(phone);
            if (!list.Contains(local)) list.Add(local);
        }
        if (list.Count > Max) return (null, $"Tối đa {Max} số.");
        return (list.Count == 0 ? null : string.Join(", ", list), null);
    }
}

/// <summary>
/// Operator 2026-12-09: the parameters of the ZNS "Thanh toán thành công và hóa đơn điện tử" (template 678643 on T.A's OA,
/// approved): sent when the order's e-invoice is issued to a buyer the OA cannot chat with. Its button ("Tra cứu hoá đơn")
/// opens https://app.hoadontudong.vn/pay/&lt;pay_token&gt;, the order's own page that shows the invoice.
/// </summary>
/// <summary>
/// Operator 2026-12-14: ZNS "Hoàn tất xác nhận pháp lý" (template 683520), sent once to the person who confirmed the last of
/// the three legal documents with a Zalo code.
/// </summary>
public static class ConsentDoneZns
{
    public const string DefaultTemplateId = "683520";
    public const string Status = "Đã xác nhận pháp lý thành công";

    private static string Cut(string? value, int max, string fallback)
    {
        var v = string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        return v.Length <= max ? v : v[..max].TrimEnd();
    }

    public static Dictionary<string, string> Data(string? personName, string? companyName, string? taxCode, DateTime confirmedAtUtc) => new()
    {
        ["customer_name"] = Cut(personName, 30, "Quý khách"),
        ["shop_name"] = Cut(companyName, 200, "Doanh nghiệp"),
        ["tax_code"] = Cut(taxCode, 30, "-"),
        ["status"] = Status,
        ["confirmed_time"] = confirmedAtUtc.AddHours(7).ToString("HH:mm:ss dd/MM/yyyy", CultureInfo.InvariantCulture),
    };
}

public static class InvoiceIssuedZns
{
    private static string Cut(string? value, int max, string fallback)
    {
        var v = string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        return v.Length <= max ? v : v[..max].TrimEnd();
    }

    public static Dictionary<string, string> Data(ZaloOaInvoice i) => new()
    {
        ["customer_name"] = Cut(i.BuyerName, 30, "Quý khách"),
        ["shop_name"] = Cut(i.CompanyName, 100, "Người bán"),
        ["order_code"] = Cut(i.OrderNo, 30, "-"),
        ["amount"] = NotificationPlanner.ZnsNumber(i.Amount),
        ["invoice_no"] = Cut(i.InvoiceNumber, 30, "-"),
        // No lookup code: the button opens the invoice without one.
        ["lookup_code"] = Cut(i.LookupCode, 30, "Xem qua nút bên dưới"),
        ["issued_time"] = (i.IssuedAtUtc ?? DateTime.UtcNow).AddHours(7).ToString("HH:mm:ss dd/MM/yyyy", CultureInfo.InvariantCulture),
        ["pay_token"] = i.Token ?? "",
    };

    /// <summary>
    /// INVOICE-DRAFT-CONFIRM (operator 2026-12-09: "vẫn sử dụng chung một mẫu ZNS … gửi 2 lần, lần đầu là nháp, lần sau là hóa
    /// đơn chính"): the same template for the draft, whose number and lookup code say it is a draft to confirm.
    /// </summary>
    public static Dictionary<string, string> DraftData(ZaloOaInvoice i) => new(Data(i))
    {
        ["invoice_no"] = "Bản nháp - chờ xác nhận",
        ["lookup_code"] = "Bấm nút bên dưới để xác nhận",
    };

    /// <summary>What the order history shows for a sent message (the buyer already sees all of it).</summary>
    public static string Summary(string templateId, IReadOnlyDictionary<string, string> data, string payUrl) =>
        $"Tin ZNS \"Thanh toán thành công và hóa đơn điện tử\" (mẫu {templateId}): đơn hàng {data["order_code"]}, số tiền {NotificationPlanner.Number(decimal.Parse(data["amount"], CultureInfo.InvariantCulture))} đ, "
        + $"số hóa đơn {data["invoice_no"]}, mã tra cứu {data["lookup_code"]}, xuất lúc {data["issued_time"]}.\nNút Tra cứu hoá đơn: {payUrl}";
}

public sealed record ZaloOaPhoneCheck(long Id, string Phone, string CodeHash);

/// <summary>Whether the OA can send a buyer's QR now: Off (no OA), NoPhone, NotLinked, Closed (linked, no interaction in 7 days), Open.</summary>
public enum ZaloOaBuyerState { Off, NoPhone, NotLinked, Closed, Open }

public sealed record ZaloOaBuyer(ZaloOaBuyerState State, string? UserId = null, string? Phone = null);

public sealed record ZaloOaPendingEvent(long Id, string EventName, string? UserId, string? Text, DateTime ReceivedAtUtc, Guid? CustomerId = null);

/// <summary>dbo.ZaloOaEvents / ZaloOaUsers / ZaloOaOrderSends (migration 083) and the order reads of the chat.</summary>
public interface IZaloOaChatStore
{
    /// <summary>Stores a webhook event; false when the same Zalo message was stored already (Zalo retries).</summary>
    Task<bool> AddEventAsync(ZaloOaEvent e, CancellationToken ct = default);
    Task<IReadOnlyList<ZaloOaPendingEvent>> PendingEventsAsync(int max, CancellationToken ct = default);
    Task MarkEventAsync(long id, string result, CancellationToken ct = default);
    /// <summary>Records an interaction; a new user is kept under <paramref name="customerId"/> (the company's own OA, null: SYSTEM OA).</summary>
    Task TouchUserAsync(string userId, DateTime atUtc, CancellationToken ct = default, Guid? customerId = null);
    /// <summary>Codes sent since <paramref name="sinceUtc"/>: to this Zalo user, and to this phone (dbo.ZaloOaPhoneChecks, migration 084).</summary>
    Task<(int ByUser, int ToPhone)> RecentChecksAsync(string userId, string phone, DateTime sinceUtc, CancellationToken ct = default);
    Task AddCheckAsync(string userId, string phone, string codeHash, DateTime expiresAtUtc, CancellationToken ct = default);
    /// <summary>The user's latest code not used, not expired and with fewer than <paramref name="maxTries"/> wrong tries.</summary>
    Task<ZaloOaPhoneCheck?> PendingCheckAsync(string userId, DateTime nowUtc, int maxTries, CancellationToken ct = default);
    Task FailCheckAsync(long id, CancellationToken ct = default);
    Task PassCheckAsync(long id, CancellationToken ct = default);
    /// <summary>The link code Hóa đơn tự động issued with this hash, not used and not expired.</summary>
    Task<ZaloOaPhoneCheck?> PortalCheckAsync(string codeHash, DateTime nowUtc, CancellationToken ct = default);
    /// <summary>True when the share-phone invitation was sent to this user since <paramref name="sinceUtc"/>.</summary>
    Task<bool> AskedSinceAsync(string userId, DateTime sinceUtc, CancellationToken ct = default);
    /// <summary>The phone (0912345678) a Zalo user shared from their account; null when they have not.</summary>
    Task<string?> UserPhoneAsync(string userId, CancellationToken ct = default);
    Task LinkUserAsync(string userId, string phone, DateTime atUtc, CancellationToken ct = default, Guid? customerId = null);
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
    /// <summary>The Zalo user linked to this phone (0912345678) that interacted last, with that time; null when none.</summary>
    Task<(string UserId, DateTime LastInteractionUtc)?> PhoneUserAsync(string phone, CancellationToken ct = default);
    /// <summary>One open order of a company with a QR (the page token is created when missing); null otherwise.</summary>
    Task<ZaloOaOrder?> OrderAsync(Guid customerId, Guid orderId, CancellationToken ct = default);
    /// <summary>Records that the order's QR went to a chat; false when it was recorded already (sent once only).</summary>
    Task<bool> MarkOrderSentAsync(Guid orderId, string userId, string result, CancellationToken ct = default);
    /// <summary>Orders of those companies whose e-invoice was issued since <paramref name="sinceUtc"/>, with a buyer phone, not announced in a chat yet.</summary>
    Task<IReadOnlyList<ZaloOaInvoice>> IssuedInvoicesAsync(DateTime sinceUtc, IReadOnlySet<string> taxCodes, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<ZaloOaInvoice>>([]);
    /// <summary>Records that the order's issued invoice went to a chat; false when it was recorded already (sent once only).</summary>
    Task<bool> MarkInvoiceSentAsync(Guid orderId, string userId, string result, CancellationToken ct = default) => Task.FromResult(false);
    /// <summary>
    /// INVOICE-DRAFT-CONFIRM: drafts waiting for the buyer's check of those companies, with a buyer phone: made since
    /// <paramref name="sinceUtc"/> and not announced yet, or announced before <paramref name="remindBeforeUtc"/> and not reminded yet.
    /// </summary>
    Task<IReadOnlyList<ZaloOaDraftInvoice>> DraftInvoicesAsync(DateTime sinceUtc, DateTime remindBeforeUtc, IReadOnlySet<string> taxCodes, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<ZaloOaDraftInvoice>>([]);
    /// <summary>Records the draft's announcement (or its one reminder); false when it was recorded already.</summary>
    Task<bool> MarkDraftSentAsync(Guid orderId, string userId, string result, bool reminder, CancellationToken ct = default) => Task.FromResult(false);
    /// <summary>Active products marked "Hiện trong lựa chọn Zalo OA" of the companies sharing the OA (their sale token is made when missing).</summary>
    Task<IReadOnlyList<ZaloOaMenuProduct>> MenuProductsAsync(IReadOnlySet<string> taxCodes, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<ZaloOaMenuProduct>>([]);
    /// <summary>Operator 2026-12-05: the companies whose own enabled Zalo OA channel has this App ID (checked again on the channel).</summary>
    Task<IReadOnlyList<Guid>> CompaniesByAppIdAsync(string appId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Guid>>([]);
    /// <summary>A company's name and tax code; null when it is not active.</summary>
    Task<(string Name, string? TaxCode)?> CompanyAsync(Guid customerId, CancellationToken ct = default) => Task.FromResult<(string, string?)?>(null);
    /// <summary>True when a company's own Zalo OA channel has this domain-verification code.</summary>
    Task<bool> CompanyVerifierAsync(string code, CancellationToken ct = default) => Task.FromResult(false);
    /// <summary>The storefronts that are on of the companies sharing the OA (step 2, operator 2026-12-05).</summary>
    Task<IReadOnlyList<ZaloOaStorefront>> StorefrontsAsync(IReadOnlySet<string> taxCodes, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<ZaloOaStorefront>>([]);
    /// <summary>A link token carrying this verified phone to the sign-up and sale pages until <paramref name="expiresUtc"/>; null when not stored.</summary>
    Task<string?> IssueInviteAsync(string phone, string userId, DateTime expiresUtc, CancellationToken ct = default) => Task.FromResult<string?>(null);
    /// <summary>An open order with a QR, for the ZNS "Yêu cầu chuyển khoản"; null when not open.</summary>
    Task<ZaloOaTransferOrder?> TransferOrderAsync(Guid customerId, Guid orderId, CancellationToken ct = default) => Task.FromResult<ZaloOaTransferOrder?>(null);
    /// <summary>
    /// Operator 2026-12-10 "Chỉ gửi qua ZNS" (dbo.Customers.ZaloZnsOnly, migration 108, default on): the company's buyers get the
    /// ZNS first, skipping the free OA chat, which is used only when the ZNS cannot be sent.
    /// </summary>
    Task<bool> ZnsOnlyAsync(Guid customerId, CancellationToken ct = default) => Task.FromResult(false);
    Task SetZnsOnlyAsync(Guid customerId, bool znsOnly, CancellationToken ct = default) => Task.CompletedTask;
}

public sealed partial class SqlZaloOaChatStore(IConfiguration configuration) : IZaloOaChatStore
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
ELSE BEGIN INSERT dbo.ZaloOaEvents(EventName,UserId,MessageId,Text,CustomerId) VALUES(@n,@u,@m,@t,@c); SELECT 1; END
""", ("@n", e.EventName), ("@u", e.UserId), ("@m", e.MessageId), ("@t", e.Text), ("@c", e.CustomerId));
        try { return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) == 1; }
        catch (SqlException ex) when (ex.Number is 2601 or 2627) { return false; }   // the same message arriving twice at once
    }

    public async Task<IReadOnlyList<ZaloOaPendingEvent>> PendingEventsAsync(int max, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, "SELECT TOP (@max) Id,EventName,UserId,Text,ReceivedAt,CustomerId FROM dbo.ZaloOaEvents WHERE ProcessedAt IS NULL ORDER BY Id", ("@max", max));
        var list = new List<ZaloOaPendingEvent>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            list.Add(new(r.GetInt64(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3), DateTime.SpecifyKind(r.GetDateTime(4), DateTimeKind.Utc), r.IsDBNull(5) ? null : r.GetGuid(5)));
        return list;
    }

    public async Task MarkEventAsync(long id, string result, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, "UPDATE dbo.ZaloOaEvents SET ProcessedAt=SYSUTCDATETIME(),Result=@r WHERE Id=@id", ("@id", id), ("@r", result.Length <= 500 ? result : result[..500]));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task TouchUserAsync(string userId, DateTime atUtc, CancellationToken ct = default, Guid? customerId = null)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, """
UPDATE dbo.ZaloOaUsers SET LastInteractionAt=CASE WHEN LastInteractionAt>@at THEN LastInteractionAt ELSE @at END WHERE UserId=@u;
IF @@ROWCOUNT=0 INSERT dbo.ZaloOaUsers(UserId,LastInteractionAt,CustomerId) VALUES(@u,@at,@c);
""", ("@u", userId), ("@at", atUtc), ("@c", customerId));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<(int ByUser, int ToPhone)> RecentChecksAsync(string userId, string phone, DateTime sinceUtc, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, """
SELECT (SELECT COUNT(*) FROM dbo.ZaloOaPhoneChecks WHERE UserId=@u AND CreatedAt>=@since),
       (SELECT COUNT(*) FROM dbo.ZaloOaPhoneChecks WHERE Phone=@p AND CreatedAt>=@since)
""", ("@u", userId), ("@p", phone), ("@since", sinceUtc));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? (r.GetInt32(0), r.GetInt32(1)) : (0, 0);
    }

    public async Task AddCheckAsync(string userId, string phone, string codeHash, DateTime expiresAtUtc, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, "INSERT dbo.ZaloOaPhoneChecks(UserId,Phone,CodeHash,ExpiresAt) VALUES(@u,@p,@h,@e)",
            ("@u", userId), ("@p", phone), ("@h", codeHash), ("@e", expiresAtUtc));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<ZaloOaPhoneCheck?> PendingCheckAsync(string userId, DateTime nowUtc, int maxTries, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, """
SELECT TOP 1 Id,Phone,CodeHash FROM dbo.ZaloOaPhoneChecks
WHERE UserId=@u AND VerifiedAt IS NULL AND ExpiresAt>@now AND Attempts<@max ORDER BY Id DESC
""", ("@u", userId), ("@now", nowUtc), ("@max", maxTries));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new(r.GetInt64(0), r.GetString(1), r.GetString(2)) : null;
    }

    public async Task<ZaloOaPhoneCheck?> PortalCheckAsync(string codeHash, DateTime nowUtc, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, """
SELECT TOP 1 Id,Phone,CodeHash FROM dbo.ZaloOaPhoneChecks
WHERE UserId=@u AND CodeHash=@h AND VerifiedAt IS NULL AND ExpiresAt>@now ORDER BY Id DESC
""", ("@u", ZaloOaChatText.PortalUser), ("@h", codeHash), ("@now", nowUtc));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new(r.GetInt64(0), r.GetString(1), r.GetString(2)) : null;
    }

    public async Task FailCheckAsync(long id, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, "UPDATE dbo.ZaloOaPhoneChecks SET Attempts=Attempts+1 WHERE Id=@id", ("@id", id));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task PassCheckAsync(long id, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, "UPDATE dbo.ZaloOaPhoneChecks SET VerifiedAt=SYSUTCDATETIME() WHERE Id=@id AND VerifiedAt IS NULL", ("@id", id));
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
        await using var cmd = Command(cn, "SELECT CASE WHEN EXISTS (SELECT 1 FROM dbo.ZaloOaUsers WHERE Phone=@p AND CustomerId IS NULL) THEN 1 ELSE 0 END", ("@p", TemporaryPasswordZns.LocalPhone(normalized)));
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

    public async Task LinkUserAsync(string userId, string phone, DateTime atUtc, CancellationToken ct = default, Guid? customerId = null)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, """
UPDATE dbo.ZaloOaUsers SET Phone=@p,LinkedAt=@at WHERE UserId=@u;
IF @@ROWCOUNT=0 INSERT dbo.ZaloOaUsers(UserId,Phone,LastInteractionAt,LinkedAt,CustomerId) VALUES(@u,@p,@at,@at,@c);
""", ("@u", userId), ("@p", phone), ("@at", atUtc), ("@c", customerId));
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
        await using var cmd = Command(cn, "SELECT Phone,UserId FROM dbo.ZaloOaUsers WHERE Phone IS NOT NULL AND CustomerId IS NULL AND LastInteractionAt>=@since ORDER BY LastInteractionAt", ("@since", sinceUtc));
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) map[r.GetString(0)] = r.GetString(1);
        return map;
    }

    public async Task<(string UserId, DateTime LastInteractionUtc)?> PhoneUserAsync(string phone, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, "SELECT TOP 1 UserId,LastInteractionAt FROM dbo.ZaloOaUsers WHERE Phone=@p AND CustomerId IS NULL ORDER BY LastInteractionAt DESC", ("@p", phone));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return (r.GetString(0), r.IsDBNull(1) ? DateTime.MinValue : DateTime.SpecifyKind(r.GetDateTime(1), DateTimeKind.Utc));
    }

    public async Task<ZaloOaOrder?> OrderAsync(Guid customerId, Guid orderId, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, $"SELECT {OrderColumns} {OrderJoins} WHERE o.CustomerId=@c AND o.Id=@o AND o.Status IN ('AWAITING_PAYMENT','PARTIALLY_PAID') AND o.QrPayload IS NOT NULL",
            ("@c", customerId), ("@o", orderId));
        var order = (await ReadOrders(cmd, ct)).FirstOrDefault();
        return order is { Token: null } ? order with { Token = await TokenAsync(cn, order, ct) } : order;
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

public sealed partial class SqlZaloOaChatStore
{
    public async Task<IReadOnlyList<ZaloOaInvoice>> IssuedInvoicesAsync(DateTime sinceUtc, IReadOnlySet<string> taxCodes, CancellationToken ct = default)
    {
        if (taxCodes.Count == 0) return [];
        var args = new List<(string, object?)> { ("@since", sinceUtc) };
        var filter = TaxFilter(taxCodes, args);
        await using var cn = await Open(ct);
        // Before migration 087 the table is missing: nothing to send rather than an error every few seconds.
        await using var cmd = Command(cn, $"""
IF OBJECT_ID(N'dbo.ZaloOaInvoiceSends', N'U') IS NOT NULL
SELECT TOP (50) {OrderColumns},o.InvoiceNumber,o.InvoiceLookupCode,o.InvoiceIssuedAt,b.Name,b.Zalo,b.ZaloInvoicePhones {OrderJoins}
WHERE o.InvoiceStatus='ISSUED' AND o.InvoiceIssuedAt>=@since AND (b.Phone IS NOT NULL OR b.Zalo IS NOT NULL OR b.ZaloInvoicePhones IS NOT NULL) AND {filter}
  AND NOT EXISTS (SELECT 1 FROM dbo.ZaloOaInvoiceSends s WHERE s.OrderId=o.Id)
ORDER BY o.InvoiceIssuedAt
""", [.. args]);
        var list = new List<ZaloOaInvoice>();
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
                list.Add(new(r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3), r.IsDBNull(6) ? null : r.GetString(6), r.IsDBNull(7) ? null : r.GetString(7),
                    r.IsDBNull(8) ? null : r.GetString(8), r.IsDBNull(9) ? null : r.GetString(9),
                    r.IsDBNull(10) ? null : DateTime.SpecifyKind(r.GetDateTime(10), DateTimeKind.Utc), r.GetDecimal(4),
                    r.IsDBNull(11) ? null : r.GetString(11), r.IsDBNull(12) ? null : r.GetString(12), r.IsDBNull(13) ? null : r.GetString(13)));
        for (var i = 0; i < list.Count; i++)
            if (list[i].Token is null)
            {
                var o = list[i];
                list[i] = o with { Token = await TokenAsync(cn, new ZaloOaOrder(o.OrderId, o.CustomerId, o.OrderNo, o.CompanyName, o.Amount, 0, null, o.BuyerPhone ?? o.BuyerZalo), ct) };
            }
        return list;
    }

    public async Task<IReadOnlyList<ZaloOaMenuProduct>> MenuProductsAsync(IReadOnlySet<string> taxCodes, CancellationToken ct = default)
    {
        if (taxCodes.Count == 0) return [];
        var args = new List<(string, object?)>();
        var filter = TaxFilter(taxCodes, args);
        await using var cn = await Open(ct);
        bool packageColumn;
        await using (var probe = Command(cn, "SELECT CASE WHEN COL_LENGTH(N'dbo.CustomerProducts', N'ServicePackageId') IS NULL THEN 0 ELSE 1 END"))
            packageColumn = Convert.ToInt32(await probe.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) == 1;
        await using var cmd = Command(cn, $"""
IF COL_LENGTH(N'dbo.CustomerProducts', N'SalePageOn') IS NOT NULL
EXEC sp_executesql N'SELECT TOP (9) p.Id,p.CustomerId,p.Name,p.Price,p.PriceIncludesTax,p.TaxRateCode,p.UnitName,p.SaleToken,
 {(packageColumn ? "CAST(CASE WHEN p.ServicePackageId IS NULL THEN 0 ELSE 1 END AS bit)" : "CAST(0 AS bit)")}
FROM dbo.CustomerProducts p JOIN dbo.Customers c ON c.Id=p.CustomerId AND c.IsDeleted=0 AND c.IsActive=1
WHERE p.SalePageOn=1 AND p.IsActive=1 AND p.Price>0 AND {filter.Replace("'", "''")} ORDER BY p.Price, p.Name', N'{string.Join(",", args.Select(a => a.Item1 + " varchar(20)"))}', {string.Join(",", args.Select(a => a.Item1 + "=" + a.Item1))}
""", [.. args]);
        var rows = new List<(Guid Id, Guid Customer, string Name, decimal Price, bool Incl, string Tax, string? Unit, string? Token, bool Package)>();
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
                rows.Add((r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetDecimal(3), r.GetBoolean(4), r.GetString(5), r.IsDBNull(6) ? null : r.GetString(6), r.IsDBNull(7) ? null : r.GetString(7), r.GetBoolean(8)));
        var list = new List<ZaloOaMenuProduct>();
        foreach (var x in rows)
        {
            var token = x.Token;
            if (token is null)
            {
                await using var t = Command(cn, """
UPDATE dbo.CustomerProducts SET SaleToken=@t WHERE Id=@p AND CustomerId=@c AND SaleToken IS NULL;
SELECT SaleToken FROM dbo.CustomerProducts WHERE Id=@p AND CustomerId=@c;
""", ("@t", Base64Url(RandomNumberGenerator.GetBytes(24))), ("@p", x.Id), ("@c", x.Customer));
                token = await t.ExecuteScalarAsync(ct) as string;
            }
            if (token is null) continue;
            // The catalogue price includes VAT unless the product says otherwise (same rule as the order form).
            var rate = int.TryParse(x.Tax, out var pct) && pct > 0 ? pct : 0;
            var price = x.Incl ? x.Price : Math.Round(x.Price * (100 + rate) / 100m, 0, MidpointRounding.AwayFromZero);
            list.Add(new(x.Id, x.Name, price, x.Unit, token, x.Package));
        }
        return list;
    }

    public async Task<IReadOnlyList<Guid>> CompaniesByAppIdAsync(string appId, CancellationToken ct = default)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(appId, "^[0-9]{5,30}$")) return [];
        await using var cn = await Open(ct);
        // Settings is the JSON the channel form saved ({"appId":"123",...}); the caller checks the App ID again on the channel.
        await using var cmd = Command(cn, """
SELECT TOP (5) CustomerId FROM dbo.NotificationChannels
WHERE Scope='CUSTOMER' AND Channel='ZALO_OA' AND IsEnabled=1 AND CustomerId IS NOT NULL AND Settings LIKE @pat
""", ("@pat", "%\"appId\":\"" + appId + "\"%"));
        var list = new List<Guid>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) list.Add(r.GetGuid(0));
        return list;
    }

    public async Task<(string Name, string? TaxCode)?> CompanyAsync(Guid customerId, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, "SELECT Name,TaxCode FROM dbo.Customers WHERE Id=@c AND IsDeleted=0 AND IsActive=1", ("@c", customerId));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? (r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1)) : null;
    }

    public async Task<bool> CompanyVerifierAsync(string code, CancellationToken ct = default)
    {
        if (!ZaloOaChatText.Verifier(code)) return false;
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, """
SELECT CASE WHEN EXISTS (SELECT 1 FROM dbo.NotificationChannels WHERE Scope='CUSTOMER' AND Channel='ZALO_OA' AND Settings LIKE @pat) THEN 1 ELSE 0 END
""", ("@pat", "%\"zaloVerifier\":\"" + code.Replace("_", "[_]") + "\"%"));
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) == 1;
    }

    public async Task<IReadOnlyList<ZaloOaStorefront>> StorefrontsAsync(IReadOnlySet<string> taxCodes, CancellationToken ct = default)
    {
        if (taxCodes.Count == 0) return [];
        var args = new List<(string, object?)>();
        var filter = TaxFilter(taxCodes, args);
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, $"""
IF OBJECT_ID(N'dbo.CustomerStorefronts', N'U') IS NOT NULL
SELECT TOP ({ZaloOaButton.Max}) COALESCE(NULLIF(LTRIM(RTRIM(sf.DisplayName)), N''), c.Name), sf.Slug
FROM dbo.CustomerStorefronts sf JOIN dbo.Customers c ON c.Id=sf.CustomerId AND c.IsDeleted=0 AND c.IsActive=1
WHERE sf.IsOn=1 AND {filter} ORDER BY c.Name
""", [.. args]);
        var list = new List<ZaloOaStorefront>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) list.Add(new(r.GetString(0), r.GetString(1)));
        return list;
    }

    public async Task<string?> IssueInviteAsync(string phone, string userId, DateTime expiresUtc, CancellationToken ct = default)
    {
        var token = Base64Url(RandomNumberGenerator.GetBytes(24));
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, """
IF OBJECT_ID(N'dbo.ZaloOaInvites', N'U') IS NULL SELECT 0;
ELSE BEGIN INSERT dbo.ZaloOaInvites(Token,Phone,ZaloUserId,ExpiresAt) VALUES(@t,@p,@u,@e); SELECT 1; END
""", ("@t", token), ("@p", phone), ("@u", userId), ("@e", expiresUtc));
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) == 1 ? token : null;
    }

    public async Task<ZaloOaTransferOrder?> TransferOrderAsync(Guid customerId, Guid orderId, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, """
SELECT o.Id,o.CustomerId,o.OrderNo,c.TaxCode,o.Amount,o.PaidAmount,b.Name,b.Phone,b.Zalo,b.ZaloPaymentPhones,
       COALESCE(ba.VaAccountNumber, CASE WHEN ba.IsNotifyAccountNumber=1 THEN ba.AccountNumber END),o.ExpiresAt,
       (SELECT TOP 1 COALESCE(d.VaAccountNumber, CASE WHEN d.IsNotifyAccountNumber=1 THEN d.AccountNumber END) FROM dbo.CustomerBankAccounts d
        WHERE d.CustomerId=o.CustomerId AND d.IsDefault=1 AND d.Status='ACTIVE'),o.Description
FROM dbo.CustomerOrders o
JOIN dbo.Customers c ON c.Id=o.CustomerId AND c.IsDeleted=0 AND c.IsActive=1
LEFT JOIN dbo.CustomerBuyers b ON b.Id=o.ContactId AND b.CustomerId=o.CustomerId
LEFT JOIN dbo.CustomerBankAccounts ba ON ba.Id=o.BankAccountId AND ba.CustomerId=o.CustomerId
WHERE o.CustomerId=@c AND o.Id=@o AND o.Status IN ('AWAITING_PAYMENT','PARTIALLY_PAID') AND o.QrPayload IS NOT NULL
""", ("@c", customerId), ("@o", orderId));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        string? S(int i) => r.IsDBNull(i) ? null : r.GetString(i);
        return new(r.GetGuid(0), r.GetGuid(1), r.GetString(2), S(3), r.GetDecimal(4), r.GetDecimal(5), S(6), S(7), S(8), S(10),
            r.IsDBNull(11) ? null : DateTime.SpecifyKind(r.GetDateTime(11), DateTimeKind.Utc), S(12), S(9), S(13));
    }

    public async Task<bool> ZnsOnlyAsync(Guid customerId, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        // Before migration 108 the column is missing: the default (on) applies.
        await using var cmd = Command(cn, """
IF COL_LENGTH(N'dbo.Customers', N'ZaloZnsOnly') IS NULL SELECT CAST(1 AS bit);
ELSE EXEC sp_executesql N'SELECT ZaloZnsOnly FROM dbo.Customers WHERE Id=@c', N'@c uniqueidentifier', @c=@c;
""", ("@c", customerId));
        return await cmd.ExecuteScalarAsync(ct) is not bool value || value;
    }

    public async Task SetZnsOnlyAsync(Guid customerId, bool znsOnly, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, """
IF COL_LENGTH(N'dbo.Customers', N'ZaloZnsOnly') IS NULL THROW 51000, 'Migration 108 (ZaloZnsOnly) has not run', 1;
EXEC sp_executesql N'UPDATE dbo.Customers SET ZaloZnsOnly=@v WHERE Id=@c', N'@c uniqueidentifier, @v bit', @c=@c, @v=@v;
""", ("@c", customerId), ("@v", znsOnly));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<IReadOnlyList<ZaloOaDraftInvoice>> DraftInvoicesAsync(DateTime sinceUtc, DateTime remindBeforeUtc, IReadOnlySet<string> taxCodes, CancellationToken ct = default)
    {
        if (taxCodes.Count == 0) return [];
        var args = new List<(string, object?)> { ("@since", sinceUtc), ("@remind", remindBeforeUtc) };
        var filter = TaxFilter(taxCodes, args);
        await using var cn = await Open(ct);
        // Before migration 107 the table is missing: nothing to send rather than an error every few seconds.
        await using var cmd = Command(cn, $"""
IF OBJECT_ID(N'dbo.ZaloOaInvoiceDraftSends', N'U') IS NOT NULL
EXEC sp_executesql N'SELECT TOP (50) {OrderColumns},o.InvoiceBuyerCheckAt,b.Name,b.Zalo,b.ZaloInvoicePhones,CAST(CASE WHEN s.OrderId IS NULL THEN 0 ELSE 1 END AS bit)
{OrderJoins.Replace("'", "''")}
LEFT JOIN dbo.ZaloOaInvoiceDraftSends s ON s.OrderId=o.Id
WHERE o.InvoiceStatus=''DRAFT'' AND o.InvoiceBuyerCheck=''WAITING'' AND (b.Phone IS NOT NULL OR b.Zalo IS NOT NULL OR b.ZaloInvoicePhones IS NOT NULL) AND {filter.Replace("'", "''")}
  AND ((s.OrderId IS NULL AND o.InvoiceBuyerCheckAt>=@since) OR (s.RemindedAt IS NULL AND s.SentAt<@remind))
ORDER BY o.InvoiceBuyerCheckAt', N'{string.Join(",", args.Select(a => a.Item1 + (a.Item1 is "@since" or "@remind" ? " datetime2" : " varchar(20)")))}', {string.Join(",", args.Select(a => a.Item1 + "=" + a.Item1))}
""", [.. args]);
        var list = new List<ZaloOaDraftInvoice>();
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
                list.Add(new(new(r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3), r.IsDBNull(6) ? null : r.GetString(6), r.IsDBNull(7) ? null : r.GetString(7),
                    null, null, r.IsDBNull(8) ? null : DateTime.SpecifyKind(r.GetDateTime(8), DateTimeKind.Utc), r.GetDecimal(4),
                    r.IsDBNull(9) ? null : r.GetString(9), r.IsDBNull(10) ? null : r.GetString(10), r.IsDBNull(11) ? null : r.GetString(11)), r.GetBoolean(12)));
        for (var i = 0; i < list.Count; i++)
            if (list[i].Invoice.Token is null)
            {
                var o = list[i].Invoice;
                list[i] = list[i] with { Invoice = o with { Token = await TokenAsync(cn, new ZaloOaOrder(o.OrderId, o.CustomerId, o.OrderNo, o.CompanyName, o.Amount, 0, null, o.BuyerPhone ?? o.BuyerZalo), ct) } };
            }
        return list;
    }

    public async Task<bool> MarkDraftSentAsync(Guid orderId, string userId, string result, bool reminder, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, reminder
            ? "UPDATE dbo.ZaloOaInvoiceDraftSends SET RemindedAt=SYSUTCDATETIME(),Result=@r WHERE OrderId=@o AND RemindedAt IS NULL; SELECT @@ROWCOUNT;"
            : """
IF EXISTS (SELECT 1 FROM dbo.ZaloOaInvoiceDraftSends WHERE OrderId=@o) SELECT 0;
ELSE BEGIN INSERT dbo.ZaloOaInvoiceDraftSends(OrderId,UserId,Result) VALUES(@o,@u,@r); SELECT 1; END
""", ("@o", orderId), ("@u", userId), ("@r", result.Length <= 500 ? result : result[..500]));
        try { return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) == 1; }
        catch (SqlException ex) when (ex.Number is 2601 or 2627) { return false; }
    }

    public async Task<bool> MarkInvoiceSentAsync(Guid orderId, string userId, string result, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, """
IF EXISTS (SELECT 1 FROM dbo.ZaloOaInvoiceSends WHERE OrderId=@o) SELECT 0;
ELSE BEGIN INSERT dbo.ZaloOaInvoiceSends(OrderId,UserId,Result) VALUES(@o,@u,@r); SELECT 1; END
""", ("@o", orderId), ("@u", userId), ("@r", result.Length <= 500 ? result : result[..500]));
        try { return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) == 1; }
        catch (SqlException ex) when (ex.Number is 2601 or 2627) { return false; }
    }
}

/// <summary>T.A's SYSTEM Zalo OA as the chat uses it: on, App ID, OA Secret Key, the shared companies, the verification code.</summary>
public sealed record ZaloOaChatSettings(NotificationChannel Channel, string AppId, string? OaSecretKey, IReadOnlySet<string> TaxCodes, string? Verifier)
{
    /// <summary>The OA owner's tax code: the first one in "sharedTaxCodes" (T.A itself).</summary>
    public string? OwnerTaxCode => System.Text.RegularExpressions.Regex.Match(Channel.Settings.GetValueOrDefault("sharedTaxCodes") ?? "", "[0-9]{10}(-[0-9]{3})?") is { Success: true } m ? m.Value : null;
    /// <summary>Operator 2026-12-05: the company whose own OA this is (null: T.A's SYSTEM OA) and its name for the welcome.</summary>
    public Guid? CustomerId { get; init; }
    public string? CompanyName { get; init; }
    public string Scope => CustomerId is null ? NotificationScope.System : NotificationScope.Customer;
}

/// <summary>Receives the OA webhook and answers the buyers (see the top of this file).</summary>
public sealed class ZaloOaChat(INotificationStore store, ISecretProtector protector, INotificationTransport transport, IZaloOaChatStore chats, TimeProvider clock,
    IConfiguration configuration, ILogger<ZaloOaChat> logger)
{
    public const string DefaultPayBaseUrl = PublicPayLinks.DefaultBase;
    /// <summary>New orders are looked at this far back (a worker that was down catches up without sending old orders).</summary>
    public static readonly TimeSpan NewOrderWindow = TimeSpan.FromHours(2);

    private string PayBaseUrl => PublicPayLinks.Base(configuration);

    /// <summary>Order history (operator 2026-12-02): each Zalo message about an order, with its text, is kept on the order.</summary>
    private Task LogAsync(Guid customerId, Guid orderId, string kind, string? actor, Guid? actorUserId, string? recipient, string? content, string? error, CancellationToken ct) =>
        OrderEventLog.AddAsync(configuration["Database:ConnectionString"], new OrderEvent(customerId, orderId, kind, actorUserId, actor, "ZALO_OA", recipient,
            content, error is null, error), ct);

    private const string WithQrPicture = "\n[Kèm ảnh mã QR thanh toán]";

    public string PayUrl(string token) => $"{PayBaseUrl}/pay/{Uri.EscapeDataString(token)}";
    public string QrUrl(string token) => $"{PayUrl(token)}/qr.png";
    /// <summary>Operator 2026-12-03: the button under a payment QR.</summary>
    public IReadOnlyList<ZaloOaButton> PayButtons(string token) => [new("Mở trang thanh toán", PayUrl(token))];
    /// <summary>Operator 2026-12-03: the invoice buttons; the order's own link shows the invoice without the lookup code.</summary>
    public IReadOnlyList<ZaloOaButton> InvoiceButtons(string token) => [new("Xem hóa đơn", PayUrl(token) + "#invoice")];
    /// <summary>The sign-in page of Hóa đơn tự động (public address).</summary>
    public string LoginUrl => $"{PayBaseUrl}/account/login";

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
    /// <summary>
    /// Operator 2026-12-05: a company's own Zalo OA (its enabled channel with App ID and OA Secret Key); null when not set up.
    /// Its tax code scopes the orders and the storefront the chat offers.
    /// </summary>
    public async Task<ZaloOaChatSettings?> CompanySettingsAsync(Guid customerId, CancellationToken ct = default)
    {
        var c = (await store.ChannelsAsync(NotificationScope.Customer, customerId, ct)).FirstOrDefault(x => x.Channel == NotificationChannelKind.ZaloOa && x.IsEnabled);
        if (c is null || c.Settings.GetValueOrDefault("appId") is not { Length: > 0 } appId) return null;
        if (await chats.CompanyAsync(customerId, ct) is not { } company) return null;
        var secrets = protector.Unprotect((await store.SecretAsync(NotificationScope.Customer, customerId, NotificationChannelKind.ZaloOa, ct))?.Secret);
        if (secrets.GetValueOrDefault("oaSecretKey") is not { Length: > 0 } key) return null;
        var verifier = c.Settings.GetValueOrDefault("zaloVerifier")?.Trim();
        IReadOnlySet<string> taxCodes = company.TaxCode is { Length: > 0 } tax ? new HashSet<string>(StringComparer.Ordinal) { tax.Trim() } : new HashSet<string>();
        return new(c, appId.Trim(), key, taxCodes, ZaloOaChatText.Verifier(verifier) ? verifier : null) { CustomerId = customerId, CompanyName = company.Name };
    }

    public async Task<bool> ReceiveAsync(string body, string? signature, CancellationToken ct = default)
    {
        var system = await SettingsAsync(ct);
        // Operator 2026-12-05: an event of another App ID may come from a company's own OA (same webhook URL for every OA).
        // The event goes to the company whose OA Secret Key signs it (another company typing the same App ID gains nothing).
        if (ZaloOaEvent.Parse(body) is { } other && other.AppId != system?.AppId)
        {
            var candidates = await chats.CompaniesByAppIdAsync(other.AppId, ct);
            foreach (var id in candidates)
                if (await CompanySettingsAsync(id, ct) is { OaSecretKey: string companyKey } company && company.AppId == other.AppId
                    && ZaloOaSignature.Verify(other.AppId, body, other.Timestamp, companyKey, signature))
                {
                    if (other.UserId is null) return true;
                    await chats.AddEventAsync(other with { CustomerId = id }, ct);
                    return true;
                }
            if (candidates.Count > 0)
            {
                logger.LogWarning("ZALO_OA_WEBHOOK_REJECTED event={Event} reason=company-signature", other.EventName);
                return false;
            }
        }
        if (system is not { OaSecretKey: string key } settings)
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

    /// <summary>Answers the stored events and announces new invoices to linked chats; returns how many messages were sent.</summary>
    public async Task<int> ProcessAsync(CancellationToken ct = default)
    {
        var pending = await chats.PendingEventsAsync(20, ct);
        var settings = await SettingsAsync(ct);
        var companies = new Dictionary<Guid, ZaloOaChatSettings?>();
        var sent = 0;
        foreach (var e in pending)
        {
            string result;
            try
            {
                var oa = settings;
                if (e.CustomerId is Guid company)   // operator 2026-12-05: answered through that company's own OA
                {
                    if (!companies.TryGetValue(company, out oa)) companies[company] = oa = await CompanySettingsAsync(company, ct);
                }
                (result, var ok) = await HandleAsync(oa, e, ct);
                if (ok) sent++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { result = "Lỗi: " + ex.GetType().Name; logger.LogWarning(ex, "ZALO_OA_EVENT_FAILED id={Id}", e.Id); }
            await chats.MarkEventAsync(e.Id, result, ct);
        }
        // Operator 2026-12-07: a new order's QR is no longer sent on its own when the QR is made; the seller presses
        // "Gửi QR qua Zalo" on the order (a buyer naming the order code, or linking the phone, still gets it).
        if (settings is not null) sent += await SendIssuedInvoicesAsync(settings, ct);
        if (settings is not null) sent += await SendDraftInvoicesAsync(settings, ct);
        return sent;
    }

    private async Task<(string Result, bool Sent)> HandleAsync(ZaloOaChatSettings? settings, ZaloOaPendingEvent e, CancellationToken ct)
    {
        if (e.UserId is not string user) return ("Không có người dùng", false);
        // Every user_* event and a follow open (or reopen) the 7-day chat window.
        // (Not user_received_message / user_seen_message: receipts of the OA's own messages are no interaction for Zalo.)
        if (ZaloOaChatText.Interaction(e.EventName)) await chats.TouchUserAsync(user, e.ReceivedAtUtc, ct, e.CustomerId);
        // Stopped following: the phone is no longer linked (Hóa đơn tự động shows "Quan tâm Zalo OA" as not done again).
        if (e.EventName == "unfollow")
        {
            await chats.UnlinkUserAsync(user, ct);
            return ("Đã bỏ liên kết số điện thoại", false);
        }
        if (settings is null) return (e.CustomerId is null ? "Kênh Zalo OA hệ thống đang tắt" : "Kênh Zalo OA của doanh nghiệp đang tắt hoặc thiếu OA Secret Key", false);

        // A link code from Hóa đơn tự động links the account's phone at once (also to move the link to another Zalo account).
        if (settings.CustomerId is null && e.EventName == "user_send_text" && ZaloOaChatText.LinkCodeIn(e.Text) is string linkCode)
            return await PortalLinkAsync(settings, user, linkCode, clock.GetUtcNow().UtcDateTime, ct);
        var code = ZaloOaChatText.OrderCode(e.Text);
        // Not linked yet. Operator 2026-12-01: no Zalo form (it asks for an address and lets anyone type any number); the user
        // sends the phone in the chat, Zalo (ZNS) delivers a one-time code to that phone, and the code sent back links it.
        // Following the OA or any other message brings the invitation, once per 7 days (again at once when an order code is
        // named), so T.A's consultation chats are not flooded. An order code itself is never trusted.
        if (await chats.UserPhoneAsync(user, ct) is not string linked)
        {
            if (!(e.EventName is "follow" or "user_submit_info" || e.EventName.StartsWith("user_send_", StringComparison.Ordinal))) return ("Đã ghi nhận sự kiện", false);
            var now = clock.GetUtcNow().UtcDateTime;
            if (NotificationCatalog.ZaloPhone(e.EventName == "user_submit_info" ? e.Text : ZaloOaChatText.PhoneIn(e.Text)) is string candidate)
                return (await StartCheckAsync(settings, user, TemporaryPasswordZns.LocalPhone(candidate), now, ct), false);
            if (ZaloOaChatText.OtpIn(e.Text) is string otp)
                return await VerifyCheckAsync(settings, user, otp, now, ct);
            // Following (again) always brings the invitation; other messages only once per 7 days.
            if (code is null && e.EventName != "follow" && !ZaloOaChatText.IsHelpRequest(e.Text) && await chats.AskedSinceAsync(user, now - ZaloOaChatText.ChatWindow, ct)) return ("Đã ghi nhận tương tác", false);
            if (settings.CustomerId is not null)   // a company's own OA: its welcome, no Hóa đơn tự động account link
                return (await ReplyAsync(settings, user, ZaloOaChatText.CompanyAskText(settings.CompanyName ?? ""), null, ct) ?? ZaloOaChatText.AskedResult, false);
            return (await ReplyAsync(settings, user, ZaloOaChatText.AskText, null, ct, [new("Lấy mã liên kết (đã có tài khoản)", PayBaseUrl)]) ?? ZaloOaChatText.AskedResult, false);
        }
        // Operator 2026-12-03: a linked user picks a line of the step-2 menu by its number, or asks for the menu again.
        if (code is null && e.EventName == "user_send_text" && ZaloOaChatText.MenuChoice(e.Text) is int choice)
            return (await SendChoiceAsync(settings, user, linked, choice, clock.GetUtcNow().UtcDateTime, ct) ?? $"Đã gửi lựa chọn {choice}", false);
        if (code is null) return ("Đã ghi nhận tương tác", false);
        var order = (await chats.OpenOrdersAsync(code, settings.TaxCodes, ct))
            .FirstOrDefault(o => NotificationCatalog.ZaloPhone(o.BuyerPhone) is string p && TemporaryPasswordZns.LocalPhone(p) == linked);
        if (order?.Token is null) return (await ReplyAsync(settings, user, ZaloOaChatText.NotFound, null, ct) ?? $"Không có đơn {code} của số đã liên kết", false);
        var reply = ZaloOaChatText.QrCaption(order);
        var buttons = PayButtons(order.Token);
        var error = await ReplyAsync(settings, user, reply, QrUrl(order.Token), ct, buttons);
        await LogAsync(order.CustomerId, order.OrderId, OrderEventKinds.ZaloQr, "Tự động trả lời khi khách nhắn mã đơn", null, order.BuyerPhone, ZaloOaChatText.WithLinks(reply, buttons) + WithQrPicture, error, ct);
        if (error is null) await chats.MarkOrderSentAsync(order.OrderId, user, "Trả lời mã đơn", ct);
        return (error ?? $"Đã gửi QR đơn {code}", error is null);
    }

    public const int CodesPerHour = 3, MaxTries = 5;
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(5);

    /// <summary>Sends a one-time code by ZNS (T.A's OTP template) to the phone the user named; returns the event result.</summary>
    private async Task<string> StartCheckAsync(ZaloOaChatSettings settings, string user, string phone, DateTime now, CancellationToken ct)
    {
        var (byUser, toPhone) = await chats.RecentChecksAsync(user, phone, now - TimeSpan.FromHours(1), ct);
        if (byUser >= CodesPerHour || toPhone >= CodesPerHour)
            return await ReplyAsync(settings, user, ZaloOaChatText.TooManyCodes, null, ct) ?? "Quá số lần gửi mã";
        // Operator 2026-12-05: a company OA without its own approved OTP template sends the code through T.A's OA.
        var otp = settings;
        if (otp.Channel.Settings.GetValueOrDefault("otpTemplateId") is not { Length: > 0 } && settings.CustomerId is not null && await SettingsAsync(ct) is { } system) otp = system;
        if (otp.Channel.Settings.GetValueOrDefault("otpTemplateId") is not { Length: > 0 } template) return "Chưa có mẫu ZNS OTP";
        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        var secret = await store.SecretAsync(otp.Scope, otp.CustomerId, NotificationChannelKind.ZaloOa, ct);
        var channel = otp.Channel with { Settings = new Dictionary<string, string>(otp.Channel.Settings) { ["templateId"] = template.Trim() } };
        var param = configuration["ZaloMiniApp:OtpTemplateParam"] is { Length: > 0 } p ? p : "otp";
        var message = new OutboxMessage($"oa-otp:{Guid.NewGuid():N}", otp.Scope, otp.CustomerId, NotificationChannelKind.ZaloOa, phone, null, "",
            new Dictionary<string, string> { [param] = code }, null);
        var sent = await transport.SendAsync(channel, protector.Unprotect(secret?.Secret), message, ct);
        await SaveTokensAsync(sent, secret, otp, ct);
        if (!sent.Ok)
        {
            logger.LogWarning("ZALO_OA_OTP_FAILED error={Error}", sent.Error);
            return await ReplyAsync(settings, user, ZaloOaChatText.CodeNotSent, null, ct) ?? "Không gửi được mã";
        }
        await chats.AddCheckAsync(user, phone, ZaloOaChatText.CodeHash(user, code), now + CodeLifetime, ct);
        return await ReplyAsync(settings, user, ZaloOaChatText.CodeSent(phone), null, ct) ?? "Đã gửi mã xác minh";
    }

    /// <summary>
    /// Issues a link code for the phone of a signed-in Hóa đơn tự động account (only a hash is stored, for 10 minutes); null when
    /// that phone asked for too many codes in the last hour.
    /// </summary>
    public static async Task<string?> IssueLinkCodeAsync(IZaloOaChatStore chats, string phone, DateTime now, CancellationToken ct = default)
    {
        var (_, toPhone) = await chats.RecentChecksAsync(ZaloOaChatText.PortalUser, phone, now - TimeSpan.FromHours(1), ct);
        if (toPhone >= LinkCodesPerHour) return null;
        var code = ZaloOaChatText.NewLinkCode();
        await chats.AddCheckAsync(ZaloOaChatText.PortalUser, phone, ZaloOaChatText.CodeHash(ZaloOaChatText.PortalUser, code), now + ZaloOaChatText.LinkCodeLifetime, ct);
        return code;
    }

    public const int LinkCodesPerHour = 10;

    /// <summary>A link code sent to the OA: a valid one links the phone it was issued for, once.</summary>
    private async Task<(string, bool)> PortalLinkAsync(ZaloOaChatSettings settings, string user, string code, DateTime now, CancellationToken ct)
    {
        if (await chats.PortalCheckAsync(ZaloOaChatText.CodeHash(ZaloOaChatText.PortalUser, code), now, ct) is not { } check)
            return (await ReplyAsync(settings, user, ZaloOaChatText.LinkCodeWrong, null, ct) ?? "Sai mã liên kết", false);
        await chats.PassCheckAsync(check.Id, ct);
        await chats.LinkUserAsync(user, check.Phone, now, ct, settings.CustomerId);
        var sentNow = await SendOrdersAsync(settings, now - ZaloOaChatText.ChatWindow, new Dictionary<string, string> { [check.Phone] = user }, ct);
        if (await SendMenuAsync(settings, user, check.Phone, now, ct) is string failed) return (failed, false);
        return ($"Đã liên kết số điện thoại bằng mã từ Hóa đơn tự động, gửi {sentNow} mã QR", sentNow > 0);
    }

    /// <summary>Checks the code the user sent back; a right one links the phone and sends what waits for it.</summary>
    private async Task<(string, bool)> VerifyCheckAsync(ZaloOaChatSettings settings, string user, string code, DateTime now, CancellationToken ct)
    {
        if (await chats.PendingCheckAsync(user, now, MaxTries, ct) is not { } check)
            return (await ReplyAsync(settings, user, ZaloOaChatText.CodeWrong, null, ct) ?? "Không có mã đang chờ", false);
        if (!ZaloOaChatText.SameHash(check.CodeHash, ZaloOaChatText.CodeHash(user, code)))
        {
            await chats.FailCheckAsync(check.Id, ct);
            return (await ReplyAsync(settings, user, ZaloOaChatText.CodeWrong, null, ct) ?? "Sai mã", false);
        }
        await chats.PassCheckAsync(check.Id, ct);
        await chats.LinkUserAsync(user, check.Phone, now, ct, settings.CustomerId);
        var sentNow = await SendOrdersAsync(settings, now - ZaloOaChatText.ChatWindow, new Dictionary<string, string> { [check.Phone] = user }, ct);
        if (await SendMenuAsync(settings, user, check.Phone, now, ct) is string failed) return (failed, false);
        return ($"Đã xác minh và liên kết số điện thoại, gửi {sentNow} mã QR", sentNow > 0);
    }

    public static readonly TimeSpan InviteLifetime = TimeSpan.FromDays(7);

    /// <summary>Step 2: the links of the menu, each carrying the verified phone for <see cref="InviteLifetime"/>.</summary>
    private async Task<IReadOnlyList<(string Label, string Name, string Url, bool Package)>> MenuLinksAsync(ZaloOaChatSettings settings, string user, string phone, DateTime now, CancellationToken ct)
    {
        var invite = await chats.IssueInviteAsync(phone, user, now + InviteLifetime, ct);
        var z = invite is null ? "" : "?z=" + Uri.EscapeDataString(invite);
        var products = (await chats.MenuProductsAsync(settings.TaxCodes, ct))
            .OrderBy(p => p.SellsPackage ? 0 : 1).ThenBy(p => p.PriceWithTax).ThenBy(p => p.Name, StringComparer.Ordinal)
            .Select(p => ($"{p.Name} - {ZaloOaChatText.Money(p.PriceWithTax)}{(p.UnitName is { Length: > 0 } u ? "/" + u : "")}", p.Name, $"{PayBaseUrl}/sp/{Uri.EscapeDataString(p.SaleToken)}{z}", p.SellsPackage))
            .ToList();
        return products;
    }

    /// <summary>The storefront page of a company, carrying the verified phone.</summary>
    public string StoreUrl(string slug, string? invite) =>
        $"{PayBaseUrl}/gian-hang/{Uri.EscapeDataString(slug)}" + (invite is null ? "" : "?z=" + Uri.EscapeDataString(invite));

    /// <summary>
    /// Step 2 (operator 2026-12-05): the storefront link(s) of the companies sharing the OA; null when sent, else why not.
    /// Returns "" when no shared company has its storefront on (the product menu is sent instead).
    /// </summary>
    private async Task<string?> SendStoresAsync(ZaloOaChatSettings settings, string user, string phone, DateTime now, CancellationToken ct)
    {
        var stores = await chats.StorefrontsAsync(settings.TaxCodes, ct);
        if (stores.Count == 0) return "";
        var invite = await chats.IssueInviteAsync(phone, user, now + InviteLifetime, ct);
        IReadOnlyList<ZaloOaButton> buttons = stores.Take(ZaloOaButton.Max)
            .Select(s => new ZaloOaButton(stores.Count == 1 ? "Xem gian hàng" : "Gian hàng " + s.Name, StoreUrl(s.Slug, invite))).ToList();
        return await ReplyAsync(settings, user, ZaloOaChatText.StoreText(phone, stores.Select(s => s.Name).ToList()), null, ct, buttons);
    }

    /// <summary>Sends step 2 (the storefront, else the product menu); null when sent, else why not.</summary>
    private async Task<string?> SendMenuAsync(ZaloOaChatSettings settings, string user, string phone, DateTime now, CancellationToken ct)
    {
        var stores = await SendStoresAsync(settings, user, phone, now, ct);
        return stores is { Length: 0 } ? await SendMenuAsync(settings, user, phone, await MenuLinksAsync(settings, user, phone, now, ct), ct) : stores;
    }

    /// <summary>The menu: one message per group with that group's "Mua …" buttons; null when all were sent, else the first failure.</summary>
    private async Task<string?> SendMenuAsync(ZaloOaChatSettings settings, string user, string phone, IReadOnlyList<(string Label, string Name, string Url, bool Package)> products, CancellationToken ct)
    {
        var texts = ZaloOaChatText.MenuTexts(phone, products.Select(p => (p.Label, p.Package)).ToList());
        var groups = new[] { true, false }.Select(g => products.Where(p => p.Package == g).ToList()).Where(g => g.Count > 0).ToList();
        string? failed = null;
        for (var i = 0; i < texts.Count; i++)
        {
            IReadOnlyList<ZaloOaButton> buttons = i < groups.Count ? groups[i].Take(ZaloOaButton.Max).Select(p => new ZaloOaButton("Mua " + p.Name, p.Url)).ToList() : [];
            failed ??= await ReplyAsync(settings, user, texts[i], null, ct, buttons);
        }
        return failed;
    }

    /// <summary>A line of the menu by its number (0: the whole menu again); null when sent, else why not.</summary>
    private async Task<string?> SendChoiceAsync(ZaloOaChatSettings settings, string user, string phone, int choice, DateTime now, CancellationToken ct)
    {
        var stores = await SendStoresAsync(settings, user, phone, now, ct);
        if (stores is not { Length: 0 }) return stores;   // sent (null) or failed: the storefront replaces the numbered menu
        var products = await MenuLinksAsync(settings, user, phone, now, ct);
        if (choice < 1 || choice > products.Count) return await SendMenuAsync(settings, user, phone, products, ct);
        var p = products[choice - 1];
        return await ReplyAsync(settings, user, $"{p.Label}\nBấm \"Mua ngay\" để xem chi tiết và tiến hành mua.", null, ct, [new("Mua ngay", p.Url)]);
    }

    /// <summary>Operator 2026-12-10: whether the company has "Chỉ gửi qua ZNS" on (default on).</summary>
    public Task<bool> ZnsOnlyAsync(Guid customerId, CancellationToken ct = default) => chats.ZnsOnlyAsync(customerId, ct);

    /// <summary>Operator 2026-12-10: turns the company's "Chỉ gửi qua ZNS" on or off.</summary>
    public Task SetZnsOnlyAsync(Guid customerId, bool znsOnly, CancellationToken ct = default) => chats.SetZnsOnlyAsync(customerId, znsOnly, ct);

    /// <summary>Whether the OA can chat with the buyer of these phones (the contact's Zalo number first, then the phone).</summary>
    public async Task<ZaloOaBuyer> BuyerAsync(IEnumerable<string?> phones, CancellationToken ct = default)
    {
        if (await SettingsAsync(ct) is null) return new(ZaloOaBuyerState.Off);
        var list = phones.Select(NotificationCatalog.ZaloPhone).OfType<string>().Select(TemporaryPasswordZns.LocalPhone).Distinct().ToList();
        if (list.Count == 0) return new(ZaloOaBuyerState.NoPhone);
        var since = clock.GetUtcNow().UtcDateTime - ZaloOaChatText.ChatWindow;
        ZaloOaBuyer found = new(ZaloOaBuyerState.NotLinked, null, list[0]);
        foreach (var phone in list)
            if (await chats.PhoneUserAsync(phone, ct) is { } u)
            {
                if (u.LastInteractionUtc >= since) return new(ZaloOaBuyerState.Open, u.UserId, phone);
                if (found.State == ZaloOaBuyerState.NotLinked) found = new(ZaloOaBuyerState.Closed, u.UserId, phone);
            }
        return found;
    }

    /// <summary>
    /// Operator 2026-12-02 ("Gửi QR qua Zalo" on an order): sends the order's QR picture to the buyer's Zalo chat now. Null when
    /// sent, else why not. <paramref name="version"/> follows the QR so Zalo does not show a cached older picture.
    /// </summary>
    public async Task<string?> SendOrderQrAsync(Guid customerId, Guid orderId, IEnumerable<string?> phones, string? version, CancellationToken ct = default,
        Guid? actorUserId = null, string? actor = null, bool tryZns = true)
    {
        var list = phones.ToList();
        var recipient = list.FirstOrDefault(p => !string.IsNullOrWhiteSpace(p));
        var buyer = await BuyerAsync(list, ct);
        // Operator 2026-12-10 "Chỉ gửi qua ZNS": the ZNS "Yêu cầu chuyển khoản" first; the chat only when it cannot be sent.
        if (tryZns && buyer.State != ZaloOaBuyerState.Off && await chats.ZnsOnlyAsync(customerId, ct) && (await TransferPlanAsync(customerId, orderId, ct)).Why is null)
        {
            var znsError = await SendOrderTransferZnsAsync(customerId, orderId, ct, actorUserId, actor);
            if (znsError is null || buyer.State != ZaloOaBuyerState.Open) return znsError;
            await LogAsync(customerId, orderId, OrderEventKinds.ZaloQr, actor, actorUserId, buyer.Phone, null, ZaloOaChatText.ZnsFallbackNote, ct);
            tryZns = false;   // the more numbers had their ZNS try already
        }
        string? refused = null;
        if (buyer is not { State: ZaloOaBuyerState.Open }) refused = buyer.State == ZaloOaBuyerState.Off ? "Chưa bật Zalo OA." : ZaloOaChatText.BuyerNote(buyer);
        var settings = refused is null ? await SettingsAsync(ct) : null;
        if (refused is null && settings is null) refused = "Chưa bật Zalo OA.";
        var order = refused is null ? await chats.OrderAsync(customerId, orderId, ct) : null;
        if (refused is null && order is not { Token: string }) refused = "Đơn không còn chờ thanh toán bằng mã QR.";
        // Operator 2026-12-05: a buyer the OA cannot chat with gets the ZNS "Yêu cầu chuyển khoản" instead, when it applies to the order.
        if (tryZns && buyer.State is ZaloOaBuyerState.NotLinked or ZaloOaBuyerState.Closed or ZaloOaBuyerState.NoPhone
            && (await TransferPlanAsync(customerId, orderId, ct)).Why is null)
            return await SendOrderTransferZnsAsync(customerId, orderId, ct, actorUserId, actor);
        if (refused is not null)
        {
            // Not sent: kept in the history too, so the seller sees why the buyer got nothing.
            await LogAsync(customerId, orderId, OrderEventKinds.ZaloQr, actor, actorUserId, recipient, null, refused, ct);
            return refused;
        }
        var user = buyer.UserId!;
        var token = order!.Token!;
        var image = QrUrl(token) + (version is { Length: > 0 } ? "?v=" + Uri.EscapeDataString(version) : "");
        var text = ZaloOaChatText.QrCaption(order);
        var buttons = PayButtons(token);
        var error = await ReplyAsync(settings!, user, text, image, ct, buttons);
        await LogAsync(customerId, orderId, OrderEventKinds.ZaloQr, actor, actorUserId, order.BuyerPhone ?? recipient, ZaloOaChatText.WithLinks(text, buttons) + WithQrPicture, error, ct);
        if (error is null) await chats.MarkOrderSentAsync(order.OrderId, user, "Người bán gửi", ct);
        else logger.LogWarning("ZALO_OA_ORDER_QR_FAILED order={Order} error={Error}", orderId, error);
        if (tryZns) await SendExtraTransferZnsAsync(customerId, orderId, list.Append(buyer.Phone), actorUserId, actor, ct);
        return error is null ? null : "Zalo không nhận tin: " + error;
    }

    private sealed record TransferPlan(ZaloOaChatSettings? Settings, ZaloOaTransferOrder? Order, string? Phone, string? TemplateId, string? Why, bool Content = false);

    /// <summary>
    /// Operator 2026-12-05 (template 676990 on T.A's OA): whether the ZNS "Yêu cầu chuyển khoản" can go for this order. Only for a
    /// company sharing the system OA, an order that receives on the account fixed in the template (payments are matched to the
    /// order by the transfer content), an amount inside Zalo's limits and a buyer with a mobile number.
    /// </summary>
    private async Task<TransferPlan> TransferPlanAsync(Guid customerId, Guid orderId, CancellationToken ct)
    {
        if (await SettingsAsync(ct) is not { } settings) return new(null, null, null, null, "Chưa bật Zalo OA.");
        // Operator 2026-12-15: once the template with the "Nội dung" row is approved and filled in, it replaces the first one.
        var withContent = settings.Channel.Settings.GetValueOrDefault("transferContentTemplateId")?.Trim();
        var content = !string.IsNullOrEmpty(withContent) && NotificationCatalog.TemplateId(withContent);
        var template = content ? withContent : settings.Channel.Settings.GetValueOrDefault("transferTemplateId")?.Trim();
        var account = settings.Channel.Settings.GetValueOrDefault("transferAccount")?.Trim();
        if (string.IsNullOrEmpty(template) || !NotificationCatalog.TemplateId(template))
            return new(settings, null, null, null, "Chưa cấu hình mẫu ZNS yêu cầu chuyển khoản.");
        if (await chats.TransferOrderAsync(customerId, orderId, ct) is not { } order) return new(settings, null, null, template, "Đơn không còn chờ thanh toán bằng mã QR.");
        var phone = new[] { order.BuyerZalo, order.BuyerPhone }.Select(NotificationCatalog.ZaloPhone).FirstOrDefault(p => p is not null);
        string? why = null;
        if (order.TaxCode is not { } tax || !settings.TaxCodes.Contains(tax.Trim())) why = "Doanh nghiệp không dùng chung Zalo OA của Hóa đơn tự động.";
        else if (string.IsNullOrEmpty(account) && !string.Equals(tax.Trim(), settings.OwnerTaxCode, StringComparison.Ordinal))
            why = "Chỉ doanh nghiệp chủ Zalo OA (mã số thuế đầu tiên trong danh sách dùng chung) được gửi mẫu yêu cầu chuyển khoản khi chưa khai tài khoản của mẫu.";
        else if (!string.Equals(order.ReceiveAccount?.Trim(), string.IsNullOrEmpty(account) ? order.DefaultReceiveAccount?.Trim() : account, StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrEmpty(order.ReceiveAccount))
            why = "Đơn nhận tiền vào tài khoản khác tài khoản của mẫu yêu cầu chuyển khoản.";
        else if (order.Remaining is < TransferRequestZns.MinAmount or >= TransferRequestZns.MaxAmount) why = "Số tiền còn phải trả nằm ngoài giới hạn của Zalo (từ 2.000 đ đến dưới 500 triệu đ).";
        else if (phone is null && ZaloExtraPhones.Parse(order.ExtraPhones).Count == 0) why = "Khách hàng chưa có số điện thoại di động.";
        return new(settings, order, phone, template, why, content);
    }

    /// <summary>The buyer's number the ZNS "Yêu cầu chuyển khoản" would go to (0912345678), or null when it does not apply to the order.</summary>
    public async Task<string?> TransferZnsPhoneAsync(Guid customerId, Guid orderId, CancellationToken ct = default) =>
        await TransferPlanAsync(customerId, orderId, ct) is { Why: null, Phone: string phone } ? TemporaryPasswordZns.LocalPhone(phone) : null;

    /// <summary>
    /// Operator 2026-12-05: sends the ZNS "Yêu cầu chuyển khoản" for the order (QR and "Chuyển khoản ngay" to the template's account,
    /// the order number as the transfer content). Null when sent, else why not; kept in the order's history either way. Zalo
    /// charges each message, so it is sent only on a seller's tap or once when a buyer orders on the sale page.
    /// </summary>
    public async Task<string?> SendOrderTransferZnsAsync(Guid customerId, Guid orderId, CancellationToken ct = default, Guid? actorUserId = null, string? actor = null)
    {
        var plan = await TransferPlanAsync(customerId, orderId, ct);
        if (plan.Why is not null)
        {
            await LogAsync(customerId, orderId, OrderEventKinds.ZaloQr, actor, actorUserId, plan.Phone, null, "Không gửi tin ZNS yêu cầu chuyển khoản: " + plan.Why, ct);
            return plan.Why;
        }
        // Operator 2026-12-09: the buyer's number and each more number the buyer gave for payment requests.
        var phones = new[] { plan.Phone }.Where(p => p is not null).Cast<string>().Concat(ZaloExtraPhones.Parse(plan.Order!.ExtraPhones)).Distinct().ToList();
        string? first = null;
        var sent = 0;
        foreach (var phone in phones)
        {
            var error = await SendTransferZnsToAsync(plan, phone, customerId, orderId, actorUserId, actor, ct);
            if (error is null) sent++; else first ??= error;
        }
        return sent > 0 ? null : first;
    }

    /// <summary>Operator 2026-12-09: after the buyer's chat got the QR, the payment request ZNS to each more number the buyer gave.</summary>
    private async Task SendExtraTransferZnsAsync(Guid customerId, Guid orderId, IEnumerable<string?> skip, Guid? actorUserId, string? actor, CancellationToken ct)
    {
        var plan = await TransferPlanAsync(customerId, orderId, ct);
        if (plan.Order is not { } order || ZaloExtraPhones.Parse(order.ExtraPhones) is not { Count: > 0 } extras) return;
        if (plan.Why is not null)
        {
            await LogAsync(customerId, orderId, OrderEventKinds.ZaloQr, actor, actorUserId, null, null, "Không gửi tin ZNS yêu cầu chuyển khoản tới các số Zalo thêm: " + plan.Why, ct);
            return;
        }
        var done = skip.Select(NotificationCatalog.ZaloPhone).Where(p => p is not null).ToHashSet();
        foreach (var phone in extras.Where(p => !done.Contains(p)))
            await SendTransferZnsToAsync(plan, phone, customerId, orderId, actorUserId, actor, ct);
    }

    private async Task<string?> SendTransferZnsToAsync(TransferPlan plan, string phone, Guid customerId, Guid orderId, Guid? actorUserId, string? actor, CancellationToken ct)
    {
        var data = TransferRequestZns.Data(plan.Order!, phone, clock.GetUtcNow().UtcDateTime, plan.Content);
        var channel = plan.Settings!.Channel with { Settings = new Dictionary<string, string>(plan.Settings.Channel.Settings) { ["templateId"] = plan.TemplateId! } };
        var message = new OutboxMessage($"transfer:{orderId:N}:{Guid.NewGuid():N}", NotificationScope.System, null, NotificationChannelKind.ZaloOa, phone, null, "", data, null);
        var (result, _) = await Dispatch.SendAsync(store, protector, transport, channel, message, ct);
        var error = result.Ok ? null : result.Error ?? "Gửi tin ZNS thất bại.";
        var local = TemporaryPasswordZns.LocalPhone(phone);
        await LogAsync(customerId, orderId, OrderEventKinds.ZaloQr, actor, actorUserId, local, TransferRequestZns.Summary(plan.TemplateId!, data), error, ct);
        if (error is null) await chats.MarkOrderSentAsync(orderId, "zns:" + local, "Tin ZNS yêu cầu chuyển khoản", ct);
        else logger.LogWarning("ZALO_ZNS_TRANSFER_FAILED order={Order} error={Error}", orderId, error);
        return error is null ? null : "Zalo không nhận tin ZNS: " + error;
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
            var text = ZaloOaChatText.QrCaption(o);
            var buttons = PayButtons(o.Token);
            var error = await ReplyAsync(settings, user, text, QrUrl(o.Token), ct, buttons);
            await LogAsync(o.CustomerId, o.OrderId, OrderEventKinds.ZaloQr, "Tự động gửi khi khách liên kết Zalo", null, o.BuyerPhone, ZaloOaChatText.WithLinks(text, buttons) + WithQrPicture, error, ct);
            if (error is null) sent++;
            else logger.LogWarning("ZALO_OA_ORDER_QR_FAILED order={Order} error={Error}", o.OrderId, error);
        }
        return sent;
    }

    /// <summary>
    /// Operator 2026-12-02: each e-invoice issued in the last <see cref="NewOrderWindow"/> is announced, once, to the buyer's
    /// linked chat that is still inside Zalo's 7-day window, with a "Xem hóa đơn" link (the payment page shows the invoice).
    /// Operator 2026-12-09: a buyer the OA cannot chat with (not linked, or quiet for 7 days) gets the approved ZNS
    /// "Thanh toán thành công và hóa đơn điện tử" (invoiceTemplateId) on their phone instead, when it is configured.
    /// Drafts are never announced (only ISSUED invoices are listed). Each send, or why it failed, is kept in the order history.
    /// </summary>
    private async Task<int> SendIssuedInvoicesAsync(ZaloOaChatSettings settings, CancellationToken ct)
    {
        if (settings.TaxCodes.Count == 0) return 0;
        var now = clock.GetUtcNow().UtcDateTime;
        var template = settings.Channel.Settings.GetValueOrDefault("invoiceTemplateId")?.Trim();
        if (string.IsNullOrEmpty(template) || !NotificationCatalog.TemplateId(template)) template = null;
        var users = await chats.ChatUsersAsync(now - ZaloOaChatText.ChatWindow + TimeSpan.FromMinutes(5), ct);
        if (users.Count == 0 && template is null) return 0;
        var sent = 0;
        foreach (var i in await chats.IssuedInvoicesAsync(now - NewOrderWindow, settings.TaxCodes, ct))
        {
            if (i.Token is null) continue;
            var phones = new[] { i.BuyerPhone, i.BuyerZalo }.Select(NotificationCatalog.ZaloPhone).Where(p => p is not null).Cast<string>().ToList();
            var user = phones.Select(p => users.TryGetValue(TemporaryPasswordZns.LocalPhone(p), out var u) ? u : null).FirstOrDefault(u => u is not null);
            var extras = ZaloExtraPhones.Parse(i.ExtraPhones).Where(p => !phones.Contains(p)).ToList();
            // Zalo's ZNS goes to the buyer's Zalo number first (the one they gave for Zalo), else their phone; then each more number.
            var phone = new[] { i.BuyerZalo, i.BuyerPhone }.Select(NotificationCatalog.ZaloPhone).FirstOrDefault(p => p is not null);
            var targets = (phone is null ? extras : extras.Prepend(phone)).ToList();
            // Operator 2026-12-10 "Chỉ gửi qua ZNS": the ZNS first; the chat only when no ZNS could be sent.
            if (template is not null && targets.Count > 0 && await chats.ZnsOnlyAsync(i.CustomerId, ct))
            {
                if (!await chats.MarkInvoiceSentAsync(i.OrderId, "zns:" + TemporaryPasswordZns.LocalPhone(targets[0]), "Đang gửi tin ZNS hóa đơn", ct)) continue;
                var ok = 0;
                foreach (var target in targets) if (await SendInvoiceZnsAsync(settings, template, i, target, ct)) ok++;
                sent += ok;
                if (ok == 0 && user is not null && await SendInvoiceChatAsync(settings, user, i, ZaloOaChatText.ZnsFallbackNote, ct)) sent++;
                continue;
            }
            if (user is not null)
            {
                // Claimed before sending: a second worker or a restart never sends the same invoice twice.
                if (!await chats.MarkInvoiceSentAsync(i.OrderId, user, "Đang gửi", ct)) continue;
                if (template is not null) foreach (var extra in extras) if (await SendInvoiceZnsAsync(settings, template, i, extra, ct)) sent++;
                if (await SendInvoiceChatAsync(settings, user, i, null, ct)) sent++;
                continue;
            }
            if (template is null || targets.Count == 0) continue;
            if (!await chats.MarkInvoiceSentAsync(i.OrderId, "zns:" + TemporaryPasswordZns.LocalPhone(targets[0]), "Đang gửi tin ZNS hóa đơn", ct)) continue;
            foreach (var target in targets) if (await SendInvoiceZnsAsync(settings, template, i, target, ct)) sent++;
        }
        return sent;
    }

    /// <summary>The issued invoice to the buyer's OA chat, kept in the order history (with <paramref name="note"/> first when set); true when sent.</summary>
    private async Task<bool> SendInvoiceChatAsync(ZaloOaChatSettings settings, string user, ZaloOaInvoice i, string? note, CancellationToken ct)
    {
        var text = ZaloOaChatText.InvoiceCaption(i);
        var buttons = InvoiceButtons(i.Token!);
        var error = await ReplyAsync(settings, user, text, null, ct, buttons);
        var content = ZaloOaChatText.WithLinks(text, buttons);
        await LogAsync(i.CustomerId, i.OrderId, OrderEventKinds.ZaloInvoice, "Tự động gửi khi xuất hóa đơn", null, i.BuyerPhone ?? i.BuyerZalo,
            note is null ? content : note + "\n" + content, error, ct);
        if (error is not null) logger.LogWarning("ZALO_OA_INVOICE_FAILED order={Order} error={Error}", i.OrderId, error);
        return error is null;
    }

    /// <summary>One ZNS "Thanh toán thành công và hóa đơn điện tử" to <paramref name="phone"/>, kept in the order history; true when sent.</summary>
    private async Task<bool> SendInvoiceZnsAsync(ZaloOaChatSettings settings, string template, ZaloOaInvoice i, string phone, CancellationToken ct)
    {
        var local = TemporaryPasswordZns.LocalPhone(phone);
        var data = InvoiceIssuedZns.Data(i);
        var channel = settings.Channel with { Settings = new Dictionary<string, string>(settings.Channel.Settings) { ["templateId"] = template } };
        var message = new OutboxMessage($"invoice:{i.OrderId:N}:{Guid.NewGuid():N}", NotificationScope.System, null, NotificationChannelKind.ZaloOa, phone, null, "", data, null);
        var (result, _) = await Dispatch.SendAsync(store, protector, transport, channel, message, ct);
        var error = result.Ok ? null : result.Error ?? "Gửi tin ZNS thất bại.";
        await LogAsync(i.CustomerId, i.OrderId, OrderEventKinds.ZaloInvoice, "Tự động gửi khi xuất hóa đơn", null, local,
            InvoiceIssuedZns.Summary(template, data, PayUrl(i.Token!)), error is null ? null : "Zalo không nhận tin ZNS: " + error, ct);
        if (error is not null) logger.LogWarning("ZALO_ZNS_INVOICE_FAILED order={Order} error={Error}", i.OrderId, error);
        return error is null;
    }

    /// <summary>INVOICE-DRAFT-CONFIRM: the buyer has not answered a draft for this long: one reminder (operator 2026-12-09: "nhắc sau 1 ngày").</summary>
    public static readonly TimeSpan DraftReminderAfter = TimeSpan.FromDays(1);

    /// <summary>
    /// INVOICE-DRAFT-CONFIRM (operator 2026-12-09): a draft made on purpose goes to the buyer like an issued invoice (linked chat
    /// inside Zalo's 7-day window, else the invoice ZNS on each number), with the same "Xem hóa đơn" link where the buyer checks
    /// and confirms it; once signed, the issued invoice is announced again by <see cref="SendIssuedInvoicesAsync"/>. A buyer who
    /// has not answered a day later is reminded once. Each send, or why it failed, is kept in the order history.
    /// </summary>
    private async Task<int> SendDraftInvoicesAsync(ZaloOaChatSettings settings, CancellationToken ct)
    {
        if (settings.TaxCodes.Count == 0) return 0;
        var now = clock.GetUtcNow().UtcDateTime;
        var template = settings.Channel.Settings.GetValueOrDefault("invoiceTemplateId")?.Trim();
        if (string.IsNullOrEmpty(template) || !NotificationCatalog.TemplateId(template)) template = null;
        var users = await chats.ChatUsersAsync(now - ZaloOaChatText.ChatWindow + TimeSpan.FromMinutes(5), ct);
        if (users.Count == 0 && template is null) return 0;
        var sent = 0;
        foreach (var (i, reminder) in await chats.DraftInvoicesAsync(now - NewOrderWindow, now - DraftReminderAfter, settings.TaxCodes, ct))
        {
            if (i.Token is null) continue;
            var what = reminder ? "Tự động nhắc xác nhận hóa đơn nháp" : "Tự động gửi khi tạo hóa đơn nháp";
            var phones = new[] { i.BuyerPhone, i.BuyerZalo }.Select(NotificationCatalog.ZaloPhone).Where(p => p is not null).Cast<string>().ToList();
            var user = phones.Select(p => users.TryGetValue(TemporaryPasswordZns.LocalPhone(p), out var u) ? u : null).FirstOrDefault(u => u is not null);
            var extras = ZaloExtraPhones.Parse(i.ExtraPhones).Where(p => !phones.Contains(p)).ToList();
            var phone = new[] { i.BuyerZalo, i.BuyerPhone }.Select(NotificationCatalog.ZaloPhone).FirstOrDefault(p => p is not null);
            var targets = (phone is null ? extras : extras.Prepend(phone)).ToList();
            // Operator 2026-12-10 "Chỉ gửi qua ZNS": the ZNS first; the chat only when no ZNS could be sent.
            if (template is not null && targets.Count > 0 && await chats.ZnsOnlyAsync(i.CustomerId, ct))
            {
                if (!await chats.MarkDraftSentAsync(i.OrderId, "zns:" + TemporaryPasswordZns.LocalPhone(targets[0]), "Đang gửi tin ZNS hóa đơn nháp", reminder, ct)) continue;
                var ok = 0;
                foreach (var target in targets) if (await SendDraftZnsAsync(settings, template, i, target, what, ct)) ok++;
                sent += ok;
                if (ok == 0 && user is not null && await SendDraftChatAsync(settings, user, i, reminder, what, ZaloOaChatText.ZnsFallbackNote, ct)) sent++;
                continue;
            }
            if (user is not null)
            {
                // Claimed before sending: a second worker or a restart never sends the same draft (or reminder) twice.
                if (!await chats.MarkDraftSentAsync(i.OrderId, user, "Đang gửi", reminder, ct)) continue;
                if (template is not null) foreach (var extra in extras) if (await SendDraftZnsAsync(settings, template, i, extra, what, ct)) sent++;
                if (await SendDraftChatAsync(settings, user, i, reminder, what, null, ct)) sent++;
                continue;
            }
            if (template is null || targets.Count == 0) continue;
            if (!await chats.MarkDraftSentAsync(i.OrderId, "zns:" + TemporaryPasswordZns.LocalPhone(targets[0]), "Đang gửi tin ZNS hóa đơn nháp", reminder, ct)) continue;
            foreach (var target in targets) if (await SendDraftZnsAsync(settings, template, i, target, what, ct)) sent++;
        }
        return sent;
    }

    /// <summary>The draft (or its reminder) to the buyer's OA chat, kept in the order history (with <paramref name="note"/> first when set); true when sent.</summary>
    private async Task<bool> SendDraftChatAsync(ZaloOaChatSettings settings, string user, ZaloOaInvoice i, bool reminder, string what, string? note, CancellationToken ct)
    {
        var text = ZaloOaChatText.DraftCaption(i, reminder);
        var buttons = InvoiceButtons(i.Token!);
        var error = await ReplyAsync(settings, user, text, null, ct, buttons);
        var content = ZaloOaChatText.WithLinks(text, buttons);
        await LogAsync(i.CustomerId, i.OrderId, OrderEventKinds.ZaloInvoiceDraft, what, null, i.BuyerPhone ?? i.BuyerZalo,
            note is null ? content : note + "\n" + content, error, ct);
        if (error is not null) logger.LogWarning("ZALO_OA_INVOICE_DRAFT_FAILED order={Order} error={Error}", i.OrderId, error);
        return error is null;
    }

    /// <summary>The invoice ZNS for a draft (<see cref="InvoiceIssuedZns.DraftData"/>) to <paramref name="phone"/>, kept in the order history; true when sent.</summary>
    private async Task<bool> SendDraftZnsAsync(ZaloOaChatSettings settings, string template, ZaloOaInvoice i, string phone, string what, CancellationToken ct)
    {
        var local = TemporaryPasswordZns.LocalPhone(phone);
        var data = InvoiceIssuedZns.DraftData(i);
        var channel = settings.Channel with { Settings = new Dictionary<string, string>(settings.Channel.Settings) { ["templateId"] = template } };
        var message = new OutboxMessage($"invoice-draft:{i.OrderId:N}:{Guid.NewGuid():N}", NotificationScope.System, null, NotificationChannelKind.ZaloOa, phone, null, "", data, null);
        var (result, _) = await Dispatch.SendAsync(store, protector, transport, channel, message, ct);
        var error = result.Ok ? null : result.Error ?? "Gửi tin ZNS thất bại.";
        await LogAsync(i.CustomerId, i.OrderId, OrderEventKinds.ZaloInvoiceDraft, what, null, local,
            InvoiceIssuedZns.Summary(template, data, PayUrl(i.Token!)), error is null ? null : "Zalo không nhận tin ZNS: " + error, ct);
        if (error is not null) logger.LogWarning("ZALO_ZNS_INVOICE_DRAFT_FAILED order={Order} error={Error}", i.OrderId, error);
        return error is null;
    }

    private async Task SaveTokensAsync(SendResult result, (byte[]? Secret, int Version)? secret, ZaloOaChatSettings settings, CancellationToken ct)
    {
        if (result.Secrets is { } fresh && secret is { } s)
            await store.ReplaceSecretAsync(settings.Scope, settings.CustomerId, NotificationChannelKind.ZaloOa, s.Version, protector.Protect(fresh), ct);
    }

    /// <summary>One chat message through T.A's OA; refreshed tokens saved on the SYSTEM row. Null when sent, else the reason.</summary>
    /// <summary>
    /// SERVICE-PACKAGES phase 2: a text notice to the Zalo user linked to <paramref name="phone"/> through T.A's OA chat, only when
    /// that user interacted with the OA within the chat window; null when sent, else why not.
    /// </summary>
    public Task<string?> NotifyPhoneAsync(string? phone, string text, CancellationToken ct = default) => NotifyPhoneAsync(phone, text, [], ct);

    /// <summary>Operator 2026-12-03: the same notice with link buttons under it.</summary>
    public async Task<string?> NotifyPhoneAsync(string? phone, string text, IReadOnlyList<ZaloOaButton> buttons, CancellationToken ct = default)
    {
        if (NotificationCatalog.ZaloPhone(phone) is not string normalized) return "Số điện thoại không hợp lệ";
        if (await SettingsAsync(ct) is not { } settings) return "Chưa bật Zalo OA hệ thống";
        if (await chats.PhoneUserAsync(TemporaryPasswordZns.LocalPhone(normalized), ct) is not { } user
            || user.LastInteractionUtc < clock.GetUtcNow().UtcDateTime - ZaloOaChatText.ChatWindow)
            return "Số này chưa tương tác với Zalo OA trong 7 ngày";
        return await ReplyAsync(settings, user.UserId, text, null, ct, buttons);
    }

    /// <summary>
    /// Operator 2026-12-03: <paramref name="buttons"/> go under the message; when Zalo refuses that message, it is sent again
    /// as plain text with the addresses written out (WithLinks), so the user still gets the links.
    /// </summary>
    private async Task<string?> ReplyAsync(ZaloOaChatSettings settings, string userId, string text, string? imageUrl, CancellationToken ct, IReadOnlyList<ZaloOaButton>? buttons = null)
    {
        var secret = await store.SecretAsync(settings.Scope, settings.CustomerId, NotificationChannelKind.ZaloOa, ct);
        if (imageUrl is not null)
        {
            // Operator 2026-12-03: uploaded first so Zalo shows it sharp; the link stays the fallback.
            var (uploaded, attachment) = await transport.UploadZaloImageAsync(settings.Channel, protector.Unprotect(secret?.Secret), imageUrl, ct);
            await SaveTokensAsync(uploaded, secret, settings, ct);
            if (attachment is not null)
            {
                imageUrl = NotificationTransport.AttachmentPrefix + attachment;
                if (uploaded.Secrets is not null) secret = await store.SecretAsync(settings.Scope, settings.CustomerId, NotificationChannelKind.ZaloOa, ct);
            }
            else logger.LogInformation("ZALO_OA_IMAGE_NOT_UPLOADED user={User}: {Error}", userId, uploaded.Error);
        }
        var result = await transport.SendZaloChatAsync(settings.Channel, protector.Unprotect(secret?.Secret), userId, text, imageUrl, buttons ?? [], ct);
        await SaveTokensAsync(result, secret, settings, ct);
        if (!result.Ok && buttons is { Count: > 0 })
        {
            logger.LogInformation("ZALO_OA_BUTTONS_REFUSED user={User}: {Error}", userId, result.Error);
            secret = await store.SecretAsync(settings.Scope, settings.CustomerId, NotificationChannelKind.ZaloOa, ct);
            result = await transport.SendZaloChatAsync(settings.Channel, protector.Unprotect(secret?.Secret), userId, ZaloOaChatText.WithLinks(text, buttons), imageUrl, ct);
            await SaveTokensAsync(result, secret, settings, ct);
        }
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
        Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddScoped<ZaloOaChat>(services);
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
            if (chat is null) return Results.NotFound();
            var system = await chat.SettingsAsync(http.RequestAborted) is { Verifier: string expected } && string.Equals(code, expected, StringComparison.Ordinal);
            // Operator 2026-12-05: each company's Zalo app verifies the same domain with its own code.
            if (!system && !await http.RequestServices.GetRequiredService<IZaloOaChatStore>().CompanyVerifierAsync(code, http.RequestAborted)) return Results.NotFound();
            return Results.Content(ZaloOaChatText.VerifierPage(code), "text/html; charset=utf-8");
        })).AllowAnonymous();
        return app;
    }
}
