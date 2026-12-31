using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using TAPortal.Integrations.Tingee;

namespace TAPortal.Integrations.Notifications;

// Notification channels (operator decision 2026-11-05, migration 020):
// - SYSTEM channels belong to T.A (set in T.A Admin): Zalo OA, Telegram bot, Telegram group, SMTP. They notify the companies
//   that use the e-invoice portal (at the addresses each company gives in "Nhận thông báo từ T.A") and T.A's staff group.
// - CUSTOMER channels belong to one company (set in its Customer Portal): Zalo OA, Telegram group, SMTP. They notify that
//   company's own buyers (email / Zalo phone of the order's buyer) and its staff group. They are only ever read for that
//   company: every store call takes the owner (scope + customer id) and filters by it.
// Secrets (passwords, tokens) are encrypted with DPAPI before they reach SQL and are never sent back to a page.

public static class NotificationScope
{
    // PORTAL (operator 2026-11-15, migration 055): T.A Portal's own channels for T.A staff (account emails, legal watch),
    // set in the "Portal" tab of "Cài đặt thông báo"; SYSTEM channels speak to customers as "Hóa đơn tự động".
    public const string System = "SYSTEM", Customer = "CUSTOMER", Portal = "PORTAL";
}

public static class NotificationChannelKind
{
    public const string ZaloOa = "ZALO_OA", TelegramBot = "TELEGRAM_BOT", TelegramGroup = "TELEGRAM_GROUP", Smtp = "SMTP";
}

public static class NotificationEvent
{
    /// <summary>A bank notification was applied to an order (paid, partly paid, ...).</summary>
    public const string Payment = "PAYMENT";
    /// <summary>A transaction needs staff: not matched to any order, or applied but to be reviewed.</summary>
    public const string Attention = "ATTENTION";

    public static readonly IReadOnlyList<(string Code, string Label)> All = [(Payment, "Đơn hàng nhận tiền"), (Attention, "Giao dịch chưa xử lý / cần xem lại")];

    /// <summary>
    /// An order's invoice could not be issued, after the automatic retries (operator 2026-12-31). Only T.A's own Telegram chat
    /// gets it: the text carries the provider's reason and covers every company.
    /// </summary>
    public const string InvoiceFailed = "INVOICE_FAILED";

    /// <summary>The events one channel can be set to send.</summary>
    public static IReadOnlyList<(string Code, string Label)> For(string scope, string channel) =>
        scope == NotificationScope.System && channel == NotificationChannelKind.TelegramGroup ? [.. All, (InvoiceFailed, "Xuất hóa đơn điện tử bị lỗi")] : All;

    private static bool Known(string code) => code == InvoiceFailed || All.Any(a => a.Code == code);

    public static IReadOnlySet<string> Parse(string? csv) =>
        (csv ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(Known).ToHashSet();

    public static string Join(IEnumerable<string> events) => string.Join(",", events.Where(Known).Distinct().Order());
}

public sealed record ChannelField(string Key, string Label, bool Secret, bool Required, string? Placeholder = null, string Icon = "pencil", string? Help = null);

/// <summary>What each channel needs, its label, and which channels each owner may configure.</summary>
public static class NotificationCatalog
{
    public static IReadOnlyList<string> Channels(string scope) => scope switch
    {
        NotificationScope.System => [NotificationChannelKind.ZaloOa, NotificationChannelKind.TelegramBot, NotificationChannelKind.TelegramGroup, NotificationChannelKind.Smtp],
        NotificationScope.Portal => [NotificationChannelKind.Smtp],
        _ => [NotificationChannelKind.ZaloOa, NotificationChannelKind.TelegramGroup, NotificationChannelKind.Smtp]
    };

    /// <summary>True when the channel's messages go to T.A staff (shown in the "Portal" tab), not to customers.</summary>
    public static bool ForStaff(string scope, string channel) =>
        scope == NotificationScope.Portal || (scope == NotificationScope.System && channel == NotificationChannelKind.TelegramGroup);

    public static bool Allowed(string scope, string channel) => Channels(scope).Contains(channel);

    public static string Label(string channel) => channel switch
    {
        NotificationChannelKind.ZaloOa => "Zalo OA (tin ZNS)",
        NotificationChannelKind.TelegramBot => "Telegram chatbot (tin riêng)",
        NotificationChannelKind.TelegramGroup => "Telegram nhóm",
        NotificationChannelKind.Smtp => "Email SMTP",
        _ => channel
    };

    public static string Icon(string channel) => channel switch
    {
        NotificationChannelKind.Smtp => "mail",
        NotificationChannelKind.ZaloOa => "phone",
        _ => "send"
    };

    /// <summary>Who receives a channel's messages, as shown next to it.</summary>
    public static string Audience(string scope, string channel) => (scope, channel) switch
    {
        (NotificationScope.System, NotificationChannelKind.TelegramGroup) => "Nhóm nhân viên T.A (hoặc chat riêng của quản trị): giao dịch cần xử lý và hóa đơn xuất lỗi của mọi khách hàng.",
        (NotificationScope.Portal, _) => "Nhân viên T.A dùng Portal: email tài khoản (mật khẩu mới sau khi đổi), bản tin theo dõi văn bản pháp luật. Chưa bật thì dùng kênh Email của Hóa đơn tự động.",
        (NotificationScope.System, _) => "Doanh nghiệp dùng hóa đơn điện tử, tại địa chỉ doanh nghiệp khai báo ở mục \"Nhận thông báo từ T.A\".",
        (_, NotificationChannelKind.TelegramGroup) => "Nhóm nhân viên của doanh nghiệp: tiền vào đơn hàng và giao dịch cần xử lý.",
        (_, NotificationChannelKind.Smtp) => "Khách hàng của doanh nghiệp (email của khách trên đơn hàng) khi đơn nhận tiền.",
        _ => "Khách hàng của doanh nghiệp (số điện thoại của khách trên đơn hàng) khi đơn nhận tiền."
    };

    public const string TemplateHelp = "JSON tham số mẫu ZNS → giá trị. Dùng được: {order_no} {amount} {paid} {total} {status} {company} {buyer} {time}; mẫu chuẩn dùng {customer_name} {shop_name} {amount_number} {paid_number} {total_number} {paid_time}.";

    public const string OtpTemplateHelp = "Mẫu \"Template xác thực\" đã được Zalo duyệt, tham số OTP tên otp. Dùng gửi mã xác minh số điện thoại của tài khoản TA Portal và Hóa đơn tự động.";

    public const string PasswordTemplateHelp = "Mẫu \"Thông tin đăng nhập tài khoản\" đã được Zalo duyệt, tham số customer_name, phone, password, issued_time. Gửi mật khẩu tạm qua Zalo khi đăng ký Hóa đơn tự động và khi T.A đặt lại mật khẩu tài khoản khách hàng.";

    public const string TransferContentTemplateHelp = "Mẫu \"Yêu cầu thanh toán đơn hàng mua dịch vụ\" đã được Zalo duyệt (mã 683523; tham số customer_name, phone_number, order_code, payment_content, price, due_date, transfer_amount, bank_transfer_note). Dòng \"Nội dung\" là tiêu đề/nội dung của đơn (ví dụ \"Nghiệm thu hợp đồng gia công phần mềm số …\"; đơn không có thì ghi \"Thanh toán đơn hàng DH…\"). Hóa đơn tự động gửi mẫu này cho khách mua của doanh nghiệp dùng chung OA khi khách chưa nhắn tin với OA: lúc khách đặt ở trang bán hàng và khi người bán bấm \"Gửi QR qua Zalo\". Mẫu cũ 676990 (không có dòng Nội dung) đã bỏ ngày 15/12/2026. Mỗi tin ZNS Zalo tính phí.";

    public const string InvoiceTemplateHelp = "Mẫu \"Thanh toán thành công và hóa đơn điện tử\" đã được Zalo duyệt (tham số customer_name, shop_name, order_code, amount, invoice_no, lookup_code, issued_time, pay_token; nút \"Tra cứu hoá đơn\" mở https://app.hoadontudong.vn/pay/<pay_token>). Khi hóa đơn điện tử của đơn được phát hành (không gửi cho hóa đơn nháp), Hóa đơn tự động gửi mẫu này tới số điện thoại người mua của doanh nghiệp dùng chung OA nếu OA không nhắn tin được với người mua (chưa nhắn với OA hoặc quá 7 ngày). Người mua đang nhắn với OA nhận tin nhắn thường, không mất phí. Mỗi tin ZNS Zalo tính phí.";

    public const string ConsentTemplateHelp = "Mẫu \"Hoàn tất xác nhận pháp lý\" (tham số customer_name, shop_name, tax_code, status, confirmed_time; nút \"Xem xác nhận\" mở https://app.hoadontudong.vn/consents). Gửi một lần tới số điện thoại người xác nhận khi doanh nghiệp xác nhận đủ 3 văn bản pháp lý bằng mã OTP. Để trống: dùng mẫu 683520. Gửi không được thì việc xác nhận vẫn hoàn tất. Mỗi tin ZNS Zalo tính phí.";

    public const string TransferAccountHelp = "Không bắt buộc. Để trống: mẫu dùng tài khoản nhận tiền mặc định đang hoạt động của doanh nghiệp chủ OA (mã số thuế đầu tiên trong danh sách dùng chung). Nhập khi tài khoản đã khai trong mẫu khác tài khoản mặc định (Zalo cố định tài khoản khi duyệt). Chỉ gửi mẫu cho đơn nhận tiền về đúng tài khoản này (tài khoản định danh VA hoặc tài khoản báo biến động của đơn); tiền khách chuyển được khớp vào đơn theo nội dung chuyển khoản.";

    public const string SharedTaxCodesHelp = "Mã số thuế các doanh nghiệp trên Hóa đơn tự động được gửi tin ZNS cho khách mua hàng của mình bằng Zalo OA này (cách nhau bởi dấu phẩy), ví dụ tài khoản của chính T.A. Doanh nghiệp đó chỉ cần nhập mã mẫu và tham số mẫu, không nhập khóa OA.";

    /// <summary>
    /// The form fields of a channel. T.A's SYSTEM Zalo OA also sends the account OTP (operator 2026-11-17), so there the
    /// payment template is optional and the OTP template id is one more field. A company that shares T.A's OA
    /// (<paramref name="sharedOa"/>, operator 2026-11-30) only sets its template: the OA keys are T.A's.
    /// </summary>
    public static IReadOnlyList<ChannelField> Fields(string channel, string? scope, bool sharedOa) =>
        sharedOa && channel == NotificationChannelKind.ZaloOa && scope == NotificationScope.Customer
            ? Fields(channel).Where(f => f.Key is "templateId" or "templateData").ToList()
            : Fields(channel, scope);

    public static IReadOnlyList<ChannelField> Fields(string channel, string? scope) => channel == NotificationChannelKind.ZaloOa && scope == NotificationScope.System
        ?
        [
            new("appId", "App ID", false, true, null, "hash"),
            new("appSecret", "Secret key của ứng dụng", true, true, null, "lock"),
            new("refreshToken", "Refresh token OA", true, true, null, "lock", "Hệ thống tự làm mới access token bằng refresh token."),
            new("accessToken", "Access token OA (không bắt buộc)", true, false, null, "lock"),
            new("otpTemplateId", "Mã mẫu ZNS OTP", false, false, null, "file-text", OtpTemplateHelp),
            new("passwordTemplateId", "Mã mẫu ZNS mật khẩu tạm", false, false, null, "file-text", PasswordTemplateHelp),
            new("transferContentTemplateId", "Mã mẫu ZNS yêu cầu chuyển khoản", false, false, "683523", "file-text", TransferContentTemplateHelp),
            new("invoiceTemplateId", "Mã mẫu ZNS thanh toán thành công và hóa đơn điện tử", false, false, "678643", "file-text", InvoiceTemplateHelp),
            new("consentTemplateId", "Mã mẫu ZNS hoàn tất xác nhận pháp lý", false, false, "683520", "file-text", ConsentTemplateHelp),
            new("transferAccount", "Số tài khoản nhận của mẫu yêu cầu chuyển khoản", false, false, "VQRQANIFW1102", "hash", TransferAccountHelp),
            new("templateId", "Mã mẫu ZNS báo thanh toán", false, false, null, "file-text", "Để trống nếu chưa gửi tin báo thanh toán qua Zalo."),
            new("templateData", "Tham số mẫu báo thanh toán (JSON)", false, false, "{\"order_code\":\"{order_no}\",\"amount\":\"{amount}\"}", "list-tree", TemplateHelp),
            new("sharedTaxCodes", "Doanh nghiệp dùng chung OA (mã số thuế)", false, false, "0101234567, 0312345678-001", "building", SharedTaxCodesHelp),
            new("oaId", "ID Zalo OA", false, false, "4423143745160052600", "hash", OaIdHelp),
            new("oaSecretKey", "OA Secret Key (webhook)", true, false, null, "lock", OaSecretKeyHelp),
            new("zaloVerifier", "Mã xác thực domain Zalo", false, false, "ABcd12EF34gh", "hash", ZaloVerifierHelp),
        ]
        : Fields(channel);

    public const string OaSecretKeyHelp = "Lấy ở developers.zalo.me → ứng dụng → Webhook, sau khi đặt Webhook URL https://webhook.hoadontudong.vn/zalo/oa. Có khóa này hệ thống mới nhận tin khách nhắn vào OA: OA mời khách nhắn số điện thoại Zalo, gửi mã xác minh qua mẫu ZNS OTP tới số đó; khách nhắn lại đúng mã thì OA gửi ảnh mã QR các đơn đang chờ thanh toán của số đó (doanh nghiệp dùng chung OA), và các đơn mới của số đó trong 7 ngày kể từ lần khách nhắn gần nhất.";

    public const string CompanyOaSecretKeyHelp = "Để Zalo OA của doanh nghiệp tự trả lời khách: ở developers.zalo.me → ứng dụng → Webhook, đặt Webhook URL https://webhook.hoadontudong.vn/zalo/oa (xác thực domain bằng mã ở ô dưới), bật sự kiện người dùng quan tâm và gửi tin nhắn, rồi dán OA Secret Key vào đây. Khi khách quan tâm OA, OA mời khách nhắn XM + số điện thoại, gửi mã xác minh qua Zalo, khách nhắn lại đúng mã thì OA gửi link gian hàng của doanh nghiệp để đặt mua.";

    public const string CompanyOtpTemplateHelp = "Mẫu \"Template xác thực\" của OA doanh nghiệp đã được Zalo duyệt, tham số OTP tên otp. Để trống thì mã xác minh được gửi bằng Zalo OA của Hóa đơn tự động.";

    public const string OaIdHelp = "Số ID của OA (đường dẫn https://zalo.me/<ID>). Có ID này, Hóa đơn tự động hiện mã QR của OA ở trang \"Zalo OA\" để doanh nghiệp gửi khách quan tâm, và bước \"Quan tâm Zalo OA\" ở Tổng quan.";

    public const string ZaloVerifierHelp ="Khi xác thực domain webhook.hoadontudong.vn ở developers.zalo.me, Zalo cho file zalo_verifier<MÃ>.html hoặc thẻ meta content=\"<MÃ>\": nhập <MÃ> vào đây, lưu, rồi bấm Xác thực bên Zalo.";

    public static IReadOnlyList<ChannelField> Fields(string channel) => channel switch
    {
        NotificationChannelKind.Smtp =>
        [
            new("host", "Máy chủ SMTP", false, true, "smtp.example.com", "server"),
            new("port", "Cổng", false, true, "587", "hash", "587 hoặc 25 (STARTTLS). Cổng 465 (SSL ngầm định) không được hỗ trợ."),
            new("username", "Tài khoản đăng nhập", false, false, "no-reply@example.com", "user"),
            new("password", "Mật khẩu", true, false, null, "lock"),
            new("fromAddress", "Email gửi đi", false, true, "no-reply@example.com", "mail"),
            new("fromName", "Tên người gửi", false, false, "Phòng kế toán", "id"),
        ],
        NotificationChannelKind.TelegramBot =>
        [
            new("botToken", "Bot token", true, true, "123456:ABC...", "lock", "Lấy từ @BotFather. Người nhận phải bấm Start với bot trước."),
        ],
        NotificationChannelKind.TelegramGroup =>
        [
            new("botToken", "Bot token", true, true, "123456:ABC...", "lock", "Lấy từ @BotFather. Bot phải được thêm vào nhóm; gửi vào chat riêng thì người nhận bấm Start với bot trước."),
            new("chatId", "Chat ID của nhóm", false, true, "-1001234567890", "hash", "Nhóm: số âm, ví dụ -1001234567890. Chat riêng: số dương của người nhận."),
        ],
        NotificationChannelKind.ZaloOa =>
        [
            new("appId", "App ID", false, true, null, "hash"),
            new("appSecret", "Secret key của ứng dụng", true, true, null, "lock"),
            new("refreshToken", "Refresh token OA", true, true, null, "lock", "Hệ thống tự làm mới access token bằng refresh token."),
            new("accessToken", "Access token OA (không bắt buộc)", true, false, null, "lock"),
            new("templateId", "Mã mẫu ZNS", false, true, null, "file-text"),
            new("templateData", "Tham số mẫu ZNS (JSON)", false, true, "{\"order_code\":\"{order_no}\",\"amount\":\"{amount}\"}", "list-tree", TemplateHelp),
            new("oaId", "ID Zalo OA của doanh nghiệp (không bắt buộc)", false, false, "1234567890123456789", "hash",
                "Số trong đường dẫn https://zalo.me/<ID> của OA. Có ID này, mục Zalo hiện mã QR OA của doanh nghiệp để gửi khách hàng quan tâm."),
            // Operator 2026-12-05: the company's own OA answers its followers like T.A's (XM<phone>, ZNS code, storefront link).
            new("oaSecretKey", "OA Secret Key (webhook, không bắt buộc)", true, false, null, "lock", CompanyOaSecretKeyHelp),
            new("otpTemplateId", "Mã mẫu ZNS OTP (không bắt buộc)", false, false, null, "file-text", CompanyOtpTemplateHelp),
            new("zaloVerifier", "Mã xác thực domain Zalo (không bắt buộc)", false, false, "ABcd12EF34gh", "hash", ZaloVerifierHelp),
        ],
        _ => []
    };

    /// <summary>Field checks; <paramref name="secrets"/> are the secrets after the form was merged into the saved ones.</summary>
    public static List<string> Validate(string channel, IReadOnlyDictionary<string, string> settings, IReadOnlyDictionary<string, string> secrets, bool enabled, string? scope = null, bool sharedOa = false)
    {
        var errors = new List<string>();
        string? V(string key) => settings.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : secrets.TryGetValue(key, out var s) && !string.IsNullOrWhiteSpace(s) ? s : null;
        if (enabled)
            foreach (var f in Fields(channel, scope, sharedOa).Where(f => f.Required && V(f.Key) is null)) errors.Add($"Vui lòng nhập {f.Label.ToLowerInvariant()}.");
        if (channel == NotificationChannelKind.ZaloOa && scope == NotificationScope.System)
        {
            if (enabled && V("otpTemplateId") is null && V("passwordTemplateId") is null && V("templateId") is null) errors.Add("Vui lòng nhập mã mẫu ZNS OTP hoặc mã mẫu báo thanh toán.");
            if ((V("templateId") is null) != (V("templateData") is null)) errors.Add("Mẫu báo thanh toán cần cả mã mẫu và tham số mẫu (JSON).");
        }
        if (V("otpTemplateId") is string otpTpl && !TemplateId(otpTpl)) errors.Add("Mã mẫu ZNS OTP chỉ gồm chữ và số.");
        if (V("passwordTemplateId") is string pwdTpl && !TemplateId(pwdTpl)) errors.Add("Mã mẫu ZNS mật khẩu tạm chỉ gồm chữ và số.");
        if (V("transferContentTemplateId") is string trcTpl && !TemplateId(trcTpl)) errors.Add("Mã mẫu ZNS yêu cầu chuyển khoản chỉ gồm chữ và số.");
        if (V("consentTemplateId") is string conTpl && !TemplateId(conTpl)) errors.Add("Mã mẫu ZNS hoàn tất xác nhận pháp lý chỉ gồm chữ và số.");
        if (V("invoiceTemplateId") is string invTpl && !TemplateId(invTpl)) errors.Add("Mã mẫu ZNS thanh toán thành công và hóa đơn điện tử chỉ gồm chữ và số.");
        if (V("transferAccount") is string trAcc && !Regex.IsMatch(trAcc, "^[A-Za-z0-9]{4,30}$")) errors.Add("Số tài khoản nhận của mẫu yêu cầu chuyển khoản chỉ gồm chữ và số.");
        if (V("port") is string port && (!int.TryParse(port, out var p) || p is not (25 or 587 or 2525))) errors.Add("Cổng SMTP chỉ nhận 587, 25 hoặc 2525 (STARTTLS).");
        if (V("host") is string host && !Regex.IsMatch(host, @"^(?=.{1,253}$)([a-zA-Z0-9-]{1,63}\.)+[a-zA-Z]{2,63}$")) errors.Add("Máy chủ SMTP phải là tên miền (ví dụ smtp.gmail.com).");
        if (V("fromAddress") is string from && !Mail(from)) errors.Add("Email gửi đi không hợp lệ.");
        if (V("botToken") is string token && !TelegramToken(token)) errors.Add("Bot token Telegram không đúng định dạng.");
        if (V("chatId") is string chat && !TelegramChat(chat)) errors.Add("Chat ID Telegram không đúng định dạng (ví dụ -1001234567890 hoặc @tennhom).");
        if (V("appId") is string app && !Regex.IsMatch(app, "^[0-9]{5,30}$")) errors.Add("App ID Zalo chỉ gồm chữ số.");
        if (V("templateId") is string tpl && !TemplateId(tpl)) errors.Add("Mã mẫu ZNS chỉ gồm chữ và số.");
        if (V("sharedTaxCodes") is string shared && TaxCodes(shared) is null) errors.Add("Mã số thuế dùng chung OA: 10 chữ số, hoặc 10 chữ số kèm -001 cho chi nhánh, cách nhau bởi dấu phẩy.");
        if (V("templateData") is string data && TemplateData(data) is null) errors.Add("Tham số mẫu ZNS phải là JSON dạng {\"tên_tham_số\":\"giá trị\"}.");
        if (V("oaId") is string oaId && !Regex.IsMatch(oaId, "^[0-9]{5,30}$")) errors.Add("ID Zalo OA chỉ gồm chữ số.");
        if (V("zaloVerifier") is string verifier && !ZaloOaChatText.Verifier(verifier)) errors.Add("Mã xác thực domain Zalo chỉ gồm chữ, số, dấu - và _ (tối đa 100 ký tự).");
        return errors;
    }

    /// <summary>The tax codes of a comma/space/newline separated list (10 digits, optionally "-" and 3 digits); null when one is not a tax code.</summary>
    public static IReadOnlySet<string>? TaxCodes(string? value)
    {
        var codes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var part in (value ?? "").Split([',', ';', ' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (!Regex.IsMatch(part, "^[0-9]{10}(-[0-9]{3})?$")) return null;
            codes.Add(part);
        }
        return codes;
    }

    /// <summary>A ZNS template id: Zalo gives numbers (e.g. 31239) and, in its documentation, hex strings.</summary>
    public static bool TemplateId(string? value) => value is not null && Regex.IsMatch(value, "^[0-9A-Za-z]{1,40}$");

    public static bool Mail(string? value) => value is { Length: <= 256 } && Regex.IsMatch(value, @"^[^@\s<>""]+@[^@\s<>""]+\.[^@\s<>""]{2,}$");
    public static bool TelegramToken(string? value) => value is not null && Regex.IsMatch(value, "^[0-9]{5,15}:[A-Za-z0-9_-]{30,60}$");
    public static bool TelegramChat(string? value) => value is not null && Regex.IsMatch(value, "^(-?[0-9]{3,20}|@[A-Za-z][A-Za-z0-9_]{4,31})$");

    /// <summary>A Vietnamese mobile number as Zalo expects it (84xxxxxxxxx); null when it is not one.</summary>
    public static string? ZaloPhone(string? value)
    {
        var digits = new string((value ?? "").Where(char.IsAsciiDigit).ToArray());
        if (digits.StartsWith("84", StringComparison.Ordinal) && digits.Length == 11) return digits;
        return digits.Length == 10 && digits[0] == '0' ? "84" + digits[1..] : null;
    }

    /// <summary>The ZNS parameter → value-template map, or null when it is not a flat JSON object of strings.</summary>
    public static Dictionary<string, string>? TemplateData(string json)
    {
        try
        {
            var map = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json);
            if (map is null || map.Count is 0 or > 20) return null;
            var result = new Dictionary<string, string>();
            foreach (var (k, v) in map)
            {
                if (!Regex.IsMatch(k, "^[A-Za-z0-9_]{1,50}$") || v.ValueKind != JsonValueKind.String) return null;
                result[k] = v.GetString()!;
            }
            return result;
        }
        catch (JsonException) { return null; }
    }
}

/// <summary>A configured channel without its secrets: what a settings page shows.</summary>
public sealed record NotificationChannel(Guid Id, string Scope, Guid? CustomerId, string Channel, bool IsEnabled, IReadOnlySet<string> Events,
    IReadOnlyDictionary<string, string> Settings, IReadOnlySet<string> SecretKeys, int SecretVersion, DateTime? LastTestAtUtc, string? LastTestResult);

/// <summary>Where T.A's system channels reach a company.</summary>
public sealed record NotificationRecipients(string? Email, string? ZaloPhone, string? TelegramChatId, IReadOnlySet<string> Events)
{
    public static readonly NotificationRecipients Empty = new(null, null, null, new HashSet<string>());
}

/// <summary>One message to send (dbo.NotificationOutbox).</summary>
public sealed record OutboxMessage(string EventKey, string Scope, Guid? CustomerId, string Channel, string Recipient, string? Subject, string Body,
    IReadOnlyDictionary<string, string>? TemplateData, long? TransactionId);

public sealed record PendingMessage(long Id, OutboxMessage Message, int Attempts);

public sealed record OutboxEntry(long Id, string Scope, Guid? CustomerId, string Channel, string Recipient, string? Subject, string Status, int Attempts,
    string? LastError, DateTime CreatedAtUtc, DateTime? SentAtUtc);

/// <summary>A transaction to notify about, with the order, company and buyer it concerns.</summary>
public sealed record NotifiableTransaction(long Id, string Status, string? Flags, string? Reason, decimal Amount, string? Content, string? AccountNumber,
    DateTime AtUtc, Guid? CustomerId, string? CompanyName, Guid? OrderId, string? OrderNo, decimal? OrderAmount, decimal? PaidAfter, string? OrderStatus,
    string? BuyerName, string? BuyerEmail, string? BuyerPhone);

/// <summary>An order whose invoice ended in an error: FAILED, or left as an unsigned draft because signing failed.</summary>
public sealed record FailedInvoice(Guid OrderId, Guid CustomerId, string? CompanyName, string OrderNo, decimal Amount, string Error, bool Draft, DateTime AtUtc);

/// <summary>Encrypts channel secrets for SQL. DPAPI LocalMachine: the three web apps on the T.A server share it.</summary>
public interface ISecretProtector
{
    byte[] Protect(IReadOnlyDictionary<string, string> secrets);
    Dictionary<string, string> Unprotect(byte[]? data);
}

[SupportedOSPlatform("windows")]
public sealed class DpapiSecretProtector : ISecretProtector
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("TAPortal.NotificationChannels.v1");

    public byte[] Protect(IReadOnlyDictionary<string, string> secrets) =>
        ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(secrets), Entropy, DataProtectionScope.LocalMachine);

    public Dictionary<string, string> Unprotect(byte[]? data) =>
        data is null || data.Length == 0 ? [] : JsonSerializer.Deserialize<Dictionary<string, string>>(ProtectedData.Unprotect(data, Entropy, DataProtectionScope.LocalMachine)) ?? [];
}

/// <summary>A company's SMTP server must be a public host (no loopback/private/link-local address): the web server never connects inside T.A's network for a customer.</summary>
public static class PublicHostGuard
{
    public static async Task<bool> IsPublicAsync(string host, CancellationToken ct)
    {
        IPAddress[] addresses;
        try { addresses = await Dns.GetHostAddressesAsync(host, ct); }
        catch (SocketException) { return false; }
        return addresses.Length > 0 && addresses.All(IsPublic);
    }

    public static bool IsPublic(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any) || ip.Equals(IPAddress.Broadcast)) return false;
        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
            return !(ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast || (ip.GetAddressBytes()[0] & 0xFE) == 0xFC);
        var b = ip.GetAddressBytes();
        return !(b[0] == 10 || b[0] == 127 || b[0] == 0 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168)
            || (b[0] == 169 && b[1] == 254) || (b[0] == 100 && b[1] >= 64 && b[1] <= 127) || b[0] >= 224);
    }
}

/// <summary>
/// Turns a transaction into the messages each configured channel should send. Messages to companies and buyers never
/// carry the processor's raw reason (it may name a partner): they get a fixed Vietnamese text.
/// </summary>
public static class NotificationPlanner
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
    public static string Money(decimal? v) => (v ?? 0).ToString("#,##0", Vi) + " ₫";
    private static string Time(DateTime utc) => utc.AddHours(7).ToString("dd/MM/yyyy HH:mm", Vi);

    public static string OrderStatusLabel(string? status) => status switch
    {
        TingeeOrderStatus.Paid => "Đã thanh toán",
        TingeeOrderStatus.Partial => "Thanh toán một phần",
        TingeeOrderStatus.Awaiting => "Chờ thanh toán",
        TingeeOrderStatus.ExpiredPaid => "QR hết hạn có giao dịch",
        TingeeOrderStatus.CancelledPaid => "Đơn hủy có giao dịch",
        _ => status ?? ""
    };

    public static IReadOnlySet<string> Events(NotifiableTransaction t)
    {
        var set = new HashSet<string>();
        if (t.OrderId is not null && t.Status is PaymentTxStatus.Matched or PaymentTxStatus.Review) set.Add(NotificationEvent.Payment);
        if (t.Status is PaymentTxStatus.Unmatched or PaymentTxStatus.Review) set.Add(NotificationEvent.Attention);
        return set;
    }

    private static string Problem(NotifiableTransaction t) => t.OrderId is null ? "chưa khớp được đơn hàng"
        : string.Join(", ", (t.Flags ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(PaymentTxText.Flag));

    private static string PaymentText(NotifiableTransaction t) =>
        $"{Kind(t.OrderNo)} {t.OrderNo}: đã nhận {Money(t.Amount)}, tổng đã thu {Money(t.PaidAfter)}/{Money(t.OrderAmount)} — {OrderStatusLabel(t.OrderStatus)}.";

    /// <summary>"Phiếu thu" for a payment collection (TT…), otherwise "Đơn".</summary>
    public static string Kind(string? number) => PaymentCollectionNo.IsCollection(number) ? "Phiếu thu" : "Đơn";

    private static string AttentionText(NotifiableTransaction t, bool forStaffOfTA) =>
        $"Giao dịch {Money(t.Amount)} vào tài khoản {t.AccountNumber} lúc {Time(t.AtUtc)} cần xử lý: "
        + (forStaffOfTA ? t.Reason ?? Problem(t) : Problem(t))
        + (t.OrderNo is null ? "" : $" ({Kind(t.OrderNo).ToLowerInvariant()} {t.OrderNo})") + $". Nội dung: {t.Content ?? "(không có)"}. Xử lý tại mục Đối soát giao dịch.";

    public static Dictionary<string, string> Values(NotifiableTransaction t) => new()
    {
        ["order_no"] = t.OrderNo ?? "", ["amount"] = Money(t.Amount), ["paid"] = Money(t.PaidAfter), ["total"] = Money(t.OrderAmount),
        ["status"] = OrderStatusLabel(t.OrderStatus), ["company"] = t.CompanyName ?? "", ["buyer"] = t.BuyerName ?? "", ["time"] = Time(t.AtUtc),
        // Standard template values (operator 2026-12-01, ZnsStandardTemplates): numbers without "₫" for ZBS "Số lượng / Số tiền"
        // parameters, "HH:mm:ss dd/MM/yyyy" for "Thời gian", names cut to the ZBS parameter lengths.
        ["customer_name"] = ZnsName.Short(t.BuyerName),
        ["shop_name"] = Cut((t.CompanyName ?? "").Trim(), 200),
        ["amount_number"] = ZnsNumber(t.Amount), ["paid_number"] = ZnsNumber(t.PaidAfter), ["total_number"] = ZnsNumber(t.OrderAmount),
        ["paid_time"] = t.AtUtc.AddHours(7).ToString("HH:mm:ss dd/MM/yyyy", CultureInfo.InvariantCulture),
    };

    /// <summary>A whole number of đồng as ZBS shows it: "1.250.000".</summary>
    public static string Number(decimal? v) => decimal.Round(v ?? 0, 0, MidpointRounding.AwayFromZero).ToString("#,##0", Vi);

    /// <summary>
    /// A ZNS NUMBER ("Số lượng / Số tiền") parameter: whole đồng, digits only ("1250000"); Zalo formats it in the message and
    /// rejects separators with -1124 "invalid format" (operator 2026-12-10, order DH261210-0001 on template 676990).
    /// </summary>
    public static string ZnsNumber(decimal? v) => decimal.Round(v ?? 0, 0, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture);

    private static string Cut(string value, int max) => value.Length <= max ? value : value[..max];

    /// <summary>Fills a ZNS parameter map: each "{name}" placeholder is replaced by its value (unknown ones are kept).</summary>
    public static Dictionary<string, string> Fill(IReadOnlyDictionary<string, string> template, IReadOnlyDictionary<string, string> values) =>
        template.ToDictionary(p => p.Key, p => Regex.Replace(p.Value, @"\{([a-z_]+)\}", m => values.TryGetValue(m.Groups[1].Value, out var v) ? v : m.Value));

    /// <summary>The Telegram message to T.A about a failed invoice; null when T.A's chat is off or not set to send it.</summary>
    public static OutboxMessage? Build(FailedInvoice f, IReadOnlyList<NotificationChannel> system)
    {
        var c = system.FirstOrDefault(c => c.Channel == NotificationChannelKind.TelegramGroup && c.IsEnabled && c.Events.Contains(NotificationEvent.InvoiceFailed));
        if (c is null || !c.Settings.TryGetValue("chatId", out var chat)) return null;
        // One message per order and reason: pressing "Xuất lại hóa đơn" with the same result again is not announced again.
        var key = $"invoice:{f.OrderId:N}:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(f.Error)))[..16]}";
        var body = $"⚠️ {(f.Draft ? "Hóa đơn chưa ký được, đang là bản nháp" : "Xuất hóa đơn lỗi")}\n[{f.CompanyName}] Đơn {f.OrderNo}, {Money(f.Amount)}, lúc {Time(f.AtUtc)}\nLý do: {f.Error}\n"
            + "Mở đơn trên Hóa đơn tự động để kiểm tra và xuất lại.";
        return new(key, NotificationScope.System, f.CustomerId, c.Channel, chat, $"Xuất hóa đơn lỗi: {f.OrderNo}", body, null, null);
    }

    public static List<OutboxMessage> Build(NotifiableTransaction t, IReadOnlyList<NotificationChannel> system, IReadOnlyList<NotificationChannel> company, NotificationRecipients recipients)
    {
        var events = Events(t);
        var list = new List<OutboxMessage>();
        void Add(NotificationChannel c, string recipient, string? subject, string body, IReadOnlyDictionary<string, string>? template = null)
        {
            var key = $"tx:{t.Id}:{c.Scope}:{c.Channel}:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(recipient)))[..16]}";
            if (list.All(m => m.EventKey != key)) list.Add(new(key, c.Scope, c.Scope == NotificationScope.Customer ? c.CustomerId : t.CustomerId, c.Channel, recipient, subject, body, template, t.Id));
        }
        bool On(NotificationChannel c, string e) => c.IsEnabled && c.Events.Contains(e) && events.Contains(e);

        foreach (var c in system)
        {
            if (c.Channel == NotificationChannelKind.TelegramGroup)
            {
                if (On(c, NotificationEvent.Attention) && c.Settings.TryGetValue("chatId", out var group))
                    Add(c, group, null, $"[{t.CompanyName ?? "Chưa gắn khách hàng"}] " + AttentionText(t, forStaffOfTA: true));
                if (On(c, NotificationEvent.Payment) && c.Settings.TryGetValue("chatId", out group))
                    Add(c, group, null, $"[{t.CompanyName}] " + PaymentText(t));
                continue;
            }
            if (t.CustomerId is null) continue;
            foreach (var e in events.Where(e => On(c, e) && recipients.Events.Contains(e)))
            {
                var body = e == NotificationEvent.Payment ? PaymentText(t) : AttentionText(t, forStaffOfTA: false);
                var subject = e == NotificationEvent.Payment ? $"{Kind(t.OrderNo)} {t.OrderNo} đã nhận {Money(t.Amount)}" : "Có giao dịch cần xử lý";
                switch (c.Channel)
                {
                    case NotificationChannelKind.Smtp when recipients.Email is string mail: Add(c, mail, subject, body); break;
                    case NotificationChannelKind.TelegramBot when recipients.TelegramChatId is string chat: Add(c, chat, null, body); break;
                    case NotificationChannelKind.ZaloOa when NotificationCatalog.ZaloPhone(recipients.ZaloPhone) is string phone && c.Settings.TryGetValue("templateData", out var tpl)
                        && NotificationCatalog.TemplateData(tpl) is { } map && e == NotificationEvent.Payment:
                        Add(c, phone, null, body, Fill(map, Values(t))); break;
                }
            }
        }

        foreach (var c in company.Where(c => c.CustomerId == t.CustomerId && t.CustomerId is not null))
        {
            switch (c.Channel)
            {
                case NotificationChannelKind.TelegramGroup when c.Settings.TryGetValue("chatId", out var group):
                    if (On(c, NotificationEvent.Payment)) Add(c, group, null, PaymentText(t));
                    if (On(c, NotificationEvent.Attention)) Add(c, group, null, AttentionText(t, forStaffOfTA: false));
                    break;
                // Buyers only hear about money on their own order.
                case NotificationChannelKind.Smtp when On(c, NotificationEvent.Payment) && NotificationCatalog.Mail(t.BuyerEmail):
                    Add(c, t.BuyerEmail!, $"{t.CompanyName}: đã nhận thanh toán {Kind(t.OrderNo).ToLowerInvariant()} {t.OrderNo}",
                        $"Kính gửi {t.BuyerName ?? "Quý khách"},\n{t.CompanyName} đã nhận {Money(t.Amount)} cho {Kind(t.OrderNo).ToLowerInvariant()} {t.OrderNo}. Tổng đã thanh toán {Money(t.PaidAfter)}/{Money(t.OrderAmount)}.\nTrân trọng.");
                    break;
                case NotificationChannelKind.ZaloOa when On(c, NotificationEvent.Payment) && NotificationCatalog.ZaloPhone(t.BuyerPhone) is string phone
                    && c.Settings.TryGetValue("templateData", out var tpl) && NotificationCatalog.TemplateData(tpl) is { } map:
                    Add(c, phone, null, PaymentText(t), Fill(map, Values(t)));
                    break;
            }
        }
        return list;
    }
}
