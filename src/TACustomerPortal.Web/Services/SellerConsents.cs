using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.SqlClient;
using TAPortal.Integrations.Notifications;
using TAPortal.Integrations.ZaloMiniApp;

namespace TACustomerPortal.Web.Services;

// SELLER-CONSENT-OTP (operator 2026-12-14): the important authorisations a seller gives Hóa đơn tự động are confirmed with a
// 6-digit code sent by Zalo to the signed-in owner's or admin's own phone, not by ticking a box. Each confirmed document is
// kept with its version, a SHA-256 of the exact text shown, who confirmed it, the phone the code went to and when (migration 112).
// Connecting an e-invoice account, turning automatic invoices on and linking a bank need the documents of that step.
public static class SellerConsentKinds
{
    public const string EInvoice = "EINVOICE_AUTH", BankLink = "BANK_LINK", DataProcessing = "DATA_PROCESSING";
}

public sealed record SellerConsentDoc(string Kind, string Title, string Version, string Summary, string Text)
{
    /// <summary>SHA-256 (hex, lower case) of the text exactly as shown, line breaks as \n.</summary>
    public string Sha256 => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Text.Replace("\r", "")))).ToLowerInvariant();
}

public static class SellerConsentDocs
{
    public const string Version = "2026-12-14";

    public static readonly SellerConsentDoc EInvoice = new(SellerConsentKinds.EInvoice, "Ủy quyền kết nối và ký số hóa đơn điện tử", Version,
        "Cho phép Hóa đơn tự động dùng tài khoản phần mềm hóa đơn điện tử của doanh nghiệp để lập, ký số từ xa và gửi hóa đơn theo cài đặt.",
        """
        1. Doanh nghiệp ủy quyền cho nền tảng Hóa đơn tự động (đơn vị vận hành nêu tại Điều 16 Điều khoản sử dụng, MST 4202032682) sử dụng tài khoản phần mềm hóa đơn điện tử mà doanh nghiệp đã kết nối để: lập hóa đơn nháp; lập và ký số hóa đơn bằng chữ ký số từ xa của doanh nghiệp tại nhà cung cấp hóa đơn điện tử; gửi hóa đơn đến cơ quan thuế để cấp mã; gửi hóa đơn cho người mua qua email, Zalo hoặc đường link trang thanh toán.
        2. Việc lập và ký hóa đơn chỉ thực hiện cho đơn hàng của doanh nghiệp đã nhận đủ tiền và theo cài đặt doanh nghiệp đã chọn (tự động ký ngay, tạo hóa đơn nháp, hoặc người mua xác nhận rồi mới ký). Hóa đơn nháp chờ người mua xác nhận quá 02 ngày được tự động ký phát hành để bảo đảm thời điểm lập hóa đơn; người mua đã báo thông tin chưa đúng thì không tự ký.
        3. Doanh nghiệp là người bán và là người lập hóa đơn, chịu trách nhiệm về nội dung hóa đơn, thời điểm lập hóa đơn, thuế suất và nghĩa vụ kê khai, nộp thuế. Hóa đơn tự động là công cụ kết nối, chuyển dữ liệu và thực hiện thao tác theo ủy quyền này; không phải tổ chức nhận ủy nhiệm lập hóa đơn và không phải tổ chức cung cấp dịch vụ hóa đơn điện tử.
        4. Thông tin đăng nhập phần mềm hóa đơn được mã hóa khi lưu, chỉ dùng cho các thao tác nêu tại khoản 1 và không cung cấp cho bên thứ ba.
        5. Doanh nghiệp có thể chấm dứt ủy quyền bất kỳ lúc nào bằng cách tắt xuất hóa đơn tự động hoặc ngắt kết nối tài khoản tại mục Hóa đơn điện tử. Hóa đơn đã lập trước thời điểm chấm dứt vẫn có hiệu lực.
        6. Ủy quyền này là một phần của Điều khoản sử dụng dịch vụ Hóa đơn tự động, được xác lập bằng phương tiện điện tử (mã xác nhận gửi qua Zalo đến số điện thoại của người xác nhận) theo Luật Giao dịch điện tử số 20/2023/QH15.
        """);

    public static readonly SellerConsentDoc BankLink = new(SellerConsentKinds.BankLink, "Đồng ý liên kết tài khoản ngân hàng nhận biến động số dư", Version,
        "Cho phép đối tác thanh toán gửi thông tin giao dịch tiền vào tài khoản của doanh nghiệp để tự động đối soát đơn hàng.",
        """
        1. Doanh nghiệp đồng ý liên kết tài khoản ngân hàng đứng tên doanh nghiệp (hoặc chủ hộ kinh doanh, cá nhân đăng ký) với nền tảng Hóa đơn tự động thông qua đối tác thanh toán, để nhận thông tin các giao dịch tiền vào: số tiền, thời gian, nội dung chuyển khoản, tài khoản và tên người chuyển (nếu ngân hàng cung cấp).
        2. Thông tin này chỉ dùng để đối soát đơn hàng, ghi nhận thanh toán, xuất hóa đơn và báo cáo cho doanh nghiệp. Nền tảng không có quyền rút, chuyển, phong tỏa tiền và không nhận, không giữ, không chi hộ tiền của doanh nghiệp hay người mua; tiền luôn chuyển thẳng vào tài khoản ngân hàng của doanh nghiệp.
        3. Doanh nghiệp xác nhận là chủ tài khoản hoặc được chủ tài khoản cho phép liên kết, và đồng ý để ngân hàng, đối tác thanh toán cung cấp thông tin giao dịch theo điều kiện của ngân hàng và quy định về thanh toán không dùng tiền mặt.
        4. Sao kê của ngân hàng là căn cứ cuối cùng. Thông báo có thể chậm hoặc gián đoạn do ngân hàng, đối tác thanh toán hoặc mạng viễn thông.
        5. Doanh nghiệp có thể hủy liên kết bất kỳ lúc nào tại mục Tài khoản ngân hàng; sau khi hủy, nền tảng không nhận thông tin giao dịch mới của tài khoản đó.
        """);

    public static readonly SellerConsentDoc DataProcessing = new(SellerConsentKinds.DataProcessing, "Thỏa thuận xử lý dữ liệu cá nhân", Version,
        "Doanh nghiệp là bên kiểm soát dữ liệu của người mua, người lao động; Hóa đơn tự động là bên xử lý theo chỉ dẫn của doanh nghiệp.",
        """
        1. Với dữ liệu cá nhân của người mua, người lao động và người liên hệ mà doanh nghiệp đưa lên nền tảng (họ tên, số điện thoại, email, địa chỉ, mã số thuế, số định danh, thông tin giao dịch), doanh nghiệp là bên kiểm soát dữ liệu; đơn vị vận hành nền tảng Hóa đơn tự động (nêu tại Điều 16 Điều khoản sử dụng) là bên xử lý dữ liệu, theo Luật Bảo vệ dữ liệu cá nhân số 91/2025/QH15 và văn bản hướng dẫn.
        2. Doanh nghiệp bảo đảm có sự đồng ý của chủ thể dữ liệu hoặc căn cứ pháp lý khác trước khi nhập dữ liệu lên nền tảng, kể cả việc người mua đồng ý nhận tin nhắn giao dịch (yêu cầu thanh toán, hóa đơn, nhắc xác nhận) qua Zalo, ZNS, email tới số điện thoại, email do doanh nghiệp cung cấp.
        3. Bên xử lý chỉ xử lý dữ liệu để cung cấp dịch vụ cho doanh nghiệp: tạo đơn, gửi yêu cầu thanh toán, đối soát, lập và gửi hóa đơn, hỗ trợ; không dùng cho quảng cáo, không mua bán dữ liệu.
        4. Bên xử lý được chuyển dữ liệu cần thiết cho các bên xử lý tiếp theo sau: đối tác thanh toán (thông báo biến động số dư), nhà cung cấp dịch vụ hóa đơn điện tử và cơ quan thuế (lập, cấp mã hóa đơn), Zalo (gửi tin nhắn giao dịch), nhà cung cấp hạ tầng máy chủ đặt tại Việt Nam. Dữ liệu được lưu trữ tại Việt Nam.
        5. Bên xử lý áp dụng biện pháp bảo vệ: mã hóa kết nối, mã hóa thông tin đăng nhập bên thứ ba, phân quyền truy cập theo vai trò, ghi nhật ký thao tác, sao lưu định kỳ. Khi phát hiện sự cố lộ, mất dữ liệu ảnh hưởng đến doanh nghiệp, bên xử lý thông báo cho doanh nghiệp trong vòng 72 giờ.
        6. Bên xử lý hỗ trợ doanh nghiệp đáp ứng yêu cầu của chủ thể dữ liệu (xem, sửa, xóa, hạn chế xử lý) trong phạm vi tính năng của nền tảng.
        7. Khi doanh nghiệp ngừng sử dụng dịch vụ, doanh nghiệp được tải về dữ liệu của mình; dữ liệu sau đó được xóa hoặc ẩn danh, trừ dữ liệu pháp luật buộc phải lưu giữ (như hóa đơn, chứng từ).
        """);

    public static IReadOnlyList<SellerConsentDoc> All { get; } = [EInvoice, BankLink, DataProcessing];

    public static SellerConsentDoc? Get(string? kind) => All.FirstOrDefault(d => d.Kind == kind);

    /// <summary>The documents one step needs: an e-invoice step needs the e-invoice authorisation, a bank link the bank consent; both the data agreement.</summary>
    public static IReadOnlyList<string> For(string step) => step switch
    {
        SellerConsentKinds.EInvoice => [SellerConsentKinds.EInvoice, SellerConsentKinds.DataProcessing],
        SellerConsentKinds.BankLink => [SellerConsentKinds.BankLink, SellerConsentKinds.DataProcessing],
        _ => [step]
    };
}

public sealed record SellerConsent(Guid CustomerId, Guid UserId, string Kind, string Version, string TextSha256, string Phone, Guid ChallengeId, DateTime ConfirmedAtUtc,
    string? Ip, string? UserAgent, string? UserName = null)
{
    public string MaskedPhone => MiniAppPhone.Masked(Phone);
}

public interface ISellerConsentStore
{
    /// <summary>The latest confirmation of each document of the company.</summary>
    Task<IReadOnlyList<SellerConsent>> LatestAsync(Guid customerId, CancellationToken ct = default);
    Task AddAsync(IReadOnlyList<SellerConsent> consents, CancellationToken ct = default);
}

public sealed class SqlSellerConsentStore(IConfiguration configuration) : ISellerConsentStore
{
    private async Task<SqlConnection> Open(CancellationToken ct)
    {
        var cn = new SqlConnection(configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Configure Database__ConnectionString"));
        await cn.OpenAsync(ct);
        return cn;
    }

    public async Task<IReadOnlyList<SellerConsent>> LatestAsync(Guid customerId, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        // Before migration 112 nothing is confirmed (the table is missing): the pages still open.
        await using var cmd = new SqlCommand("""
IF OBJECT_ID(N'dbo.CustomerConsents', N'U') IS NOT NULL
SELECT x.CustomerId,x.UserId,x.Kind,x.Version,x.TextSha256,x.Phone,x.ChallengeId,x.ConfirmedAt,x.Ip,x.UserAgent,u.DisplayName
FROM (SELECT *,ROW_NUMBER() OVER (PARTITION BY Kind ORDER BY ConfirmedAt DESC) AS n FROM dbo.CustomerConsents WHERE CustomerId=@c) x
LEFT JOIN dbo.Users u ON u.Id=x.UserId WHERE x.n=1
""", cn);
        cmd.Parameters.AddWithValue("@c", customerId);
        var list = new List<SellerConsent>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            list.Add(new(r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5), r.GetGuid(6),
                DateTime.SpecifyKind(r.GetDateTime(7), DateTimeKind.Utc), r.IsDBNull(8) ? null : r.GetString(8), r.IsDBNull(9) ? null : r.GetString(9),
                r.IsDBNull(10) ? null : r.GetString(10)));
        return list;
    }

    public async Task AddAsync(IReadOnlyList<SellerConsent> consents, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        foreach (var c in consents)
        {
            await using var cmd = new SqlCommand("""
INSERT dbo.CustomerConsents(CustomerId,UserId,Kind,Version,TextSha256,Phone,ChallengeId,ConfirmedAt,Ip,UserAgent)
VALUES(@c,@u,@k,@v,@h,@p,@ch,@at,@ip,@ua)
""", cn, tx);
            cmd.Parameters.AddWithValue("@c", c.CustomerId);
            cmd.Parameters.AddWithValue("@u", c.UserId);
            cmd.Parameters.Add("@k", System.Data.SqlDbType.VarChar, 30).Value = c.Kind;
            cmd.Parameters.Add("@v", System.Data.SqlDbType.VarChar, 20).Value = c.Version;
            cmd.Parameters.Add("@h", System.Data.SqlDbType.Char, 64).Value = c.TextSha256;
            cmd.Parameters.Add("@p", System.Data.SqlDbType.VarChar, 15).Value = c.Phone;
            cmd.Parameters.AddWithValue("@ch", c.ChallengeId);
            cmd.Parameters.AddWithValue("@at", c.ConfirmedAtUtc);
            cmd.Parameters.Add("@ip", System.Data.SqlDbType.VarChar, 45).Value = c.Ip is { Length: <= 45 } ip ? ip : DBNull.Value;
            cmd.Parameters.Add("@ua", System.Data.SqlDbType.NVarChar, 300).Value = c.UserAgent is { } ua ? (ua.Length > 300 ? ua[..300] : ua) : DBNull.Value;
            await cmd.ExecuteNonQueryAsync(ct);
        }
        await tx.CommitAsync(ct);
    }
}

/// <summary>Operator 2026-12-14: told once a company has confirmed every document; null when sent, else the reason.</summary>
public interface ISellerConsentNotice
{
    Task<string?> SendAsync(string phone, string? personName, string? companyName, string? taxCode, DateTime confirmedAtUtc, CancellationToken ct = default);
}

/// <summary>The ZNS "Hoàn tất xác nhận pháp lý" through the SYSTEM Zalo OA (template set in Admin, 683520 by default).</summary>
public sealed class ZnsSellerConsentNotice(IZnsSender sender, NotificationSettings settings) : ISellerConsentNotice
{
    public async Task<string?> SendAsync(string phone, string? personName, string? companyName, string? taxCode, DateTime confirmedAtUtc, CancellationToken ct = default) =>
        await settings.SystemConsentTemplateIdAsync(ct) is string templateId
            ? await sender.SendAsync(phone, templateId, ConsentDoneZns.Data(personName, companyName, taxCode, confirmedAtUtc), ct)
            : "Chưa bật kênh Zalo OA hệ thống.";
}

/// <summary>Sends the confirmation code and records the documents once the code is right.</summary>
public sealed class SellerConsents(ISellerConsentStore store, PhoneVerification otp, TimeProvider clock, ILogger<SellerConsents> logger,
    IEnumerable<ISellerConsentNotice> notices)
{
    public async Task<IReadOnlyList<SellerConsent>> CurrentAsync(Guid customerId, CancellationToken ct = default) =>
        (await store.LatestAsync(customerId, ct)).Where(c => SellerConsentDocs.Get(c.Kind) is { } d && d.Version == c.Version && d.Sha256 == c.TextSha256).ToList();

    /// <summary>The documents of <paramref name="step"/> not yet confirmed in their current version.</summary>
    public async Task<IReadOnlyList<SellerConsentDoc>> MissingAsync(Guid customerId, string step, CancellationToken ct = default)
    {
        var current = (await CurrentAsync(customerId, ct)).Select(c => c.Kind).ToHashSet();
        return SellerConsentDocs.For(step).Where(k => !current.Contains(k)).Select(k => SellerConsentDocs.Get(k)!).ToList();
    }

    public Task<OtpRequest> SendAsync(Guid userId, string? ip, CancellationToken ct = default) => otp.RequestAsync(userId, PhoneVerification.ConsentPurpose, ip, ct);

    /// <summary>Null when the code is right and the documents are recorded, else the message for the user.</summary>
    public async Task<string?> ConfirmAsync(Guid customerId, Guid userId, IReadOnlyList<string> kinds, Guid challengeId, string? code, string? ip, string? userAgent,
        CancellationToken ct = default, string? companyName = null, string? taxCode = null)
    {
        var docs = kinds.Distinct().Select(SellerConsentDocs.Get).OfType<SellerConsentDoc>().ToList();
        if (docs.Count == 0) return "Chọn văn bản cần xác nhận.";
        var (phone, error) = await otp.UseCodeAsync(userId, challengeId, code, PhoneVerification.ConsentPurpose, ct);
        if (phone is null) return error;
        var now = clock.GetUtcNow().UtcDateTime;
        var before = (await CurrentAsync(customerId, ct)).Select(c => c.Kind).ToHashSet();
        await store.AddAsync(docs.Select(d => new SellerConsent(customerId, userId, d.Kind, d.Version, d.Sha256, phone, challengeId, now, ip, userAgent)).ToList(), ct);
        logger.LogInformation("SELLER_CONSENT_CONFIRMED customer={Customer} user={User} kinds={Kinds} version={Version}", customerId, userId,
            string.Join(",", docs.Select(d => d.Kind)), SellerConsentDocs.Version);
        if (SellerConsentDocs.All.Any(d => !before.Contains(d.Kind)))
        {
            var after = await CurrentAsync(customerId, ct);
            if (SellerConsentDocs.All.All(d => after.Any(c => c.Kind == d.Kind)))
                await NotifyAsync(customerId, phone, after.FirstOrDefault(c => c.UserId == userId)?.UserName, companyName, taxCode, now, ct);
        }
        return null;
    }

    /// <summary>
    /// Operator 2026-12-14: "nếu có được chuyển thì tốt, nếu chưa có thì vẫn chờ mẫu được duyệt": the message never undoes or
    /// blocks the confirmation; a failure is only logged.
    /// </summary>
    private async Task NotifyAsync(Guid customerId, string phone, string? personName, string? companyName, string? taxCode, DateTime at, CancellationToken ct)
    {
        foreach (var notice in notices)
        {
            try
            {
                var error = await notice.SendAsync(phone, personName, companyName, taxCode, at, ct);
                if (error is null) logger.LogInformation("SELLER_CONSENT_ZNS_SENT customer={Customer}", customerId);
                else logger.LogWarning("SELLER_CONSENT_ZNS_FAILED customer={Customer} error={Error}", customerId, error);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "SELLER_CONSENT_ZNS_FAILED customer={Customer}", customerId);
            }
        }
    }
}
