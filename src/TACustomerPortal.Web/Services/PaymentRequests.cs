using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Ganss.Xss;
using Microsoft.Data.SqlClient;
using TACustomerPortal.Web.Models;
using TAPortal.Integrations;
using TAPortal.Integrations.SoftDreams;
using TAPortal.Integrations.Tingee;

namespace TACustomerPortal.Web.Services;

// SERVICE-PACKAGES phase 7 (operator 2026-12-03: "Làm luôn phần 7"): payment request templates ("mẫu phiếu đề nghị thanh toán").
// - Thư viện mẫu: built-in templates (below); a workspace picks one and sets its title, colour, texts and signer.
// - Mẫu riêng: a Word, Excel or PDF file the company uploads; the analysis (PaymentRequestAi) turns it into HTML with the
//   {{placeholders}} below and the place of the QR code; the company checks the preview and approves it (READY) before use.
// - The plan's CustomTemplates limits the custom templates of a service account (library templates are unlimited).
// Templates are filled with an order or a payment collection and printed (or saved as PDF) from the browser; the buyer opens
// the same page from the payment link.

public static class PaymentRequestKinds
{
    public const string Library = "LIBRARY", Custom = "CUSTOM";
}

public static class PaymentRequestStatus
{
    public const string Draft = "DRAFT", Ready = "READY", Failed = "FAILED";

    public static string Label(string status) => status switch
    {
        Draft => "Chờ duyệt",
        Failed => "Chưa phân tích được",
        _ => "Đang dùng được"
    };
}

public sealed record PaymentRequestTemplate(Guid Id, string Name, string Kind, string? LibraryCode, string? Title, string? AccentColor, string? Intro,
    string? Footer, string? SignerTitle, string? SignerName, bool ShowLines, string? Html, string? SourceFileName, string Status, string? AnalysisNote,
    string? AiModel, int? AiInputTokens, int? AiOutputTokens, decimal? AiCostUsd, bool IsDefault, DateTime CreatedAt, DateTime? UpdatedAt)
{
    public bool IsCustom => Kind == PaymentRequestKinds.Custom;
    public bool IsReady => Status == PaymentRequestStatus.Ready;
    /// <summary>The built-in template used while a workspace has none of its own (Id is empty: nothing stored).</summary>
    public bool IsBuiltIn => Id == Guid.Empty;
    public PaymentRequestLibraryItem? Library => IsCustom ? null : PaymentRequestLibrary.Find(LibraryCode);
    public string Body => IsCustom ? Html ?? "" : (Library ?? PaymentRequestLibrary.Items[0]).Html;
    public string EffectiveTitle => string.IsNullOrWhiteSpace(Title) ? PaymentRequestLibrary.DefaultTitle : Title;
    public string EffectiveAccent => PaymentRequestRules.IsColor(AccentColor) ? AccentColor! : (Library ?? PaymentRequestLibrary.Items[0]).Accent;

    public static PaymentRequestTemplate BuiltIn => new(Guid.Empty, "Mẫu chuẩn (mặc định)", PaymentRequestKinds.Library, PaymentRequestLibrary.Items[0].Code,
        null, null, null, null, null, null, true, null, null, PaymentRequestStatus.Ready, null, null, null, null, null, true, DateTime.MinValue, null);
}

public sealed record PaymentRequestLibraryItem(string Code, string Name, string Description, string Accent, string Html);

/// <summary>Placeholders a template may use, with their label (shown to the company) and a sample value (preview).</summary>
public sealed record PaymentRequestField(string Key, string Label, string Sample, bool Html = false);

public sealed record PaymentRequestSeller(string Name, string? TaxCode, string? Address, string? Phone, string? Email);

public sealed record PaymentRequestLine(string Name, string? Unit, decimal? Quantity, decimal? UnitPrice, decimal Amount, string? Note = null);

/// <summary>What one payment request shows: an order or a payment collection, its buyer, the receiving account and the QR.</summary>
public sealed record PaymentRequestData(string DocNo, DateTime CreatedUtc, DateTime? DueUtc, string? Description, decimal Total, decimal Paid, decimal Due,
    PaymentRequestSeller Seller, string? LogoDataUri, string? BuyerName, string? BuyerTaxCode, string? BuyerAddress, string? BuyerPhone, string? BuyerEmail,
    string? BankName, string? AccountNumber, string? AccountName, string? QrPayload, string? PayUrl, IReadOnlyList<PaymentRequestLine> Lines, bool IsCollection, string? VaAccount = null)
{
    /// <summary>
    /// Operator 2026-12-07: "Số tài khoản" is the bank account itself; when the QR pays into a virtual account (VA, letters and
    /// digits) that VA goes on its own line "Số tài khoản VA" (same rule as the QR picture on the order page).
    /// </summary>
    public static (string? Account, string? Va) Accounts(BankAccount? bank, string? qrAccount)
    {
        var key = qrAccount ?? bank?.ReceiveAccount;
        return key is not null && !key.All(char.IsAsciiDigit) && !string.IsNullOrWhiteSpace(bank?.AccountNumber) ? (bank!.AccountNumber, key) : (key, null);
    }

    public static PaymentRequestData FromOrder(Order order, string status, Contact? contact, BankAccount? bank, PaymentRequestSeller seller, string? logo, string? payUrl)
    {
        var open = status is OrderStatus.Awaiting or OrderStatus.Partial && order.QrPayload is not null && order.Remaining > 0;
        var (account, va) = Accounts(bank, order.QrAccount);
        return new(order.OrderNo, order.CreatedAt, open ? order.ExpiresAt : null, order.Description, order.Amount, order.PaidAmount, order.Remaining,
            seller, logo, contact?.LegalName ?? contact?.Name ?? order.ContactName, contact?.TaxCode, contact?.Address, contact?.Phone, contact?.Email,
            bank?.BankName, account, bank?.AccountName, open ? order.QrPayload : null, payUrl,
            order.Lines.Select(l => new PaymentRequestLine(l.ItemName, l.UnitName, l.Quantity, l.UnitPrice, l.Total)).ToList(), false, va);
    }

    public static PaymentRequestData FromCollection(Collection c, string status, Contact? contact, BankAccount? bank, PaymentRequestSeller seller, string? logo, string? payUrl)
    {
        var open = PaymentCollectionStatus.IsOpen(status) && c.QrPayload is not null && c.Due > 0;
        var (account, va) = Accounts(bank, c.QrAccount);
        return new(c.CollectionNo, c.CreatedAt, open ? c.ExpiresAt : null, c.Description, c.Amount, c.PaidAmount, c.Due,
            seller, logo, contact?.LegalName ?? contact?.Name ?? c.ContactName, contact?.TaxCode, contact?.Address, contact?.Phone, contact?.Email,
            bank?.BankName, account, bank?.AccountName, open ? c.QrPayload : null, payUrl,
            c.Orders.OrderBy(o => o.Position).Select(o => new PaymentRequestLine("Đơn " + o.OrderNo, null, null, null, o.DueAtCreate,
                (o.Description is null ? "" : o.Description + " · ") + o.CreatedAt.AddHours(7).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture))).ToList(), true, va);
    }

    /// <summary>Made-up data for the preview of a template (the company's own name and logo, a sample buyer and order).</summary>
    public static PaymentRequestData Sample(PaymentRequestSeller seller, string? logo, DateTime nowUtc) =>
        new("DH0001", nowUtc, nowUtc.AddDays(3), "Thanh toán đơn hàng tháng này", 3_300_000, 300_000, 3_000_000, seller, logo,
            "Công ty TNHH Khách Hàng Mẫu", "0101234567", "12 Nguyễn Trãi, Thanh Xuân, Hà Nội", "0901234567", "ketoan@khachhangmau.vn",
            "Vietcombank", "1234567890", "CONG TY MAU", "00020101021238570010A000000727012700069704360113123456789010208QRIBFTTA53037045405300005802VN62100806DH00016304ABCD",
            "https://app.hoadontudong.vn/pay/vi-du", [new("Dịch vụ tư vấn kế toán", "Tháng", 1, 2_000_000, 2_200_000), new("Phí xử lý hóa đơn", "Gói", 1, 1_000_000, 1_100_000)], false, "VQRQMAU0001");
}

public static class PaymentRequestLibrary
{
    public const string DefaultTitle = "PHIẾU ĐỀ NGHỊ THANH TOÁN";
    public const string DefaultIntro = "Căn cứ hàng hóa, dịch vụ đã cung cấp, chúng tôi trân trọng đề nghị Quý khách thanh toán số tiền dưới đây.";
    public const string DefaultFooter = "Trân trọng cảm ơn Quý khách đã tin dùng sản phẩm, dịch vụ của chúng tôi.";
    public const string DefaultSignerTitle = "Người lập phiếu";

    private const string Bank = """
<table style="width:100%;border-collapse:collapse;margin-top:14px"><tr>
<td style="vertical-align:top;padding:10px 12px;border:1px solid #d9dde3">
<div style="font-weight:bold;margin-bottom:4px">Thông tin chuyển khoản</div>
{{#NganHang}}<div>Ngân hàng: <b>{{NganHang}}</b></div>{{/NganHang}}
{{#SoTaiKhoan}}<div>Số tài khoản: <b>{{SoTaiKhoan}}</b></div>{{/SoTaiKhoan}}
{{#SoTaiKhoanVA}}<div>Số tài khoản VA: <b>{{SoTaiKhoanVA}}</b></div>{{/SoTaiKhoanVA}}
{{#ChuTaiKhoan}}<div>Chủ tài khoản: <b>{{ChuTaiKhoan}}</b></div>{{/ChuTaiKhoan}}
<div>Nội dung chuyển khoản: <b>{{NoiDungChuyenKhoan}}</b></div>
{{#LinkThanhToan}}<div style="margin-top:4px">Thanh toán trực tuyến: {{LinkThanhToan}}</div>{{/LinkThanhToan}}
</td>
<td style="width:190px;text-align:center;vertical-align:top;padding:8px;border:1px solid #d9dde3">{{QR}}<div style="font-size:12px;color:#555">Quét mã bằng ứng dụng ngân hàng</div></td>
</tr></table>
""";

    private const string Sign = """
<table style="width:100%;border-collapse:collapse;margin-top:18px"><tr><td style="width:50%"></td>
<td style="text-align:center;vertical-align:top"><div>Ngày {{NgayLap}}</div><div style="font-weight:bold">{{ChucDanhKy}}</div><div style="font-style:italic;font-size:12px">(Ký, ghi rõ họ tên)</div><div style="height:70px"></div><div style="font-weight:bold">{{NguoiKy}}</div></td></tr></table>
""";

    private static readonly string Classic = """
<div style="font-family:'Times New Roman',Times,serif;font-size:14px;color:#111;line-height:1.5">
<table style="width:100%;border-collapse:collapse"><tr>
<td style="width:86px;vertical-align:top">{{Logo}}</td>
<td style="vertical-align:top"><div style="font-weight:bold;font-size:15px;text-transform:uppercase">{{TenDoanhNghiep}}</div>
{{#MaSoThueDoanhNghiep}}<div>Mã số thuế: {{MaSoThueDoanhNghiep}}</div>{{/MaSoThueDoanhNghiep}}
{{#DiaChiDoanhNghiep}}<div>Địa chỉ: {{DiaChiDoanhNghiep}}</div>{{/DiaChiDoanhNghiep}}
{{#DienThoaiDoanhNghiep}}<div>Điện thoại: {{DienThoaiDoanhNghiep}}</div>{{/DienThoaiDoanhNghiep}}</td>
<td style="width:150px;text-align:right;vertical-align:top">Số: <b>{{SoPhieu}}</b><br>Ngày: {{NgayLap}}</td></tr></table>
<h1 style="text-align:center;font-size:21px;margin:22px 0 14px;color:{{MauChuDao}}">{{TieuDe}}</h1>
<div>Kính gửi: <b>{{TenKhachHang}}</b></div>
{{#MaSoThue}}<div>Mã số thuế: {{MaSoThue}}</div>{{/MaSoThue}}
{{#DiaChi}}<div>Địa chỉ: {{DiaChi}}</div>{{/DiaChi}}
<p style="margin:12px 0 8px">{{LoiMoDau}}</p>
{{#NoiDung}}<div>Nội dung: {{NoiDung}}</div>{{/NoiDung}}
{{ChiTiet}}
<table style="width:100%;border-collapse:collapse;margin-top:10px">
<tr><td style="padding:3px 0">Tổng giá trị</td><td style="text-align:right">{{TongTien}}</td></tr>
{{#DaThanhToan}}<tr><td style="padding:3px 0">Đã thanh toán</td><td style="text-align:right">{{DaThanhToan}}</td></tr>{{/DaThanhToan}}
<tr><td style="padding:6px 0;font-weight:bold;border-top:1px solid #111">Số tiền đề nghị thanh toán</td><td style="text-align:right;font-weight:bold;font-size:16px;border-top:1px solid #111;color:{{MauChuDao}}">{{SoTien}}</td></tr>
</table>
<div style="font-style:italic">Bằng chữ: {{SoTienBangChu}}</div>
{{#HanThanhToan}}<div style="margin-top:4px">Hạn thanh toán: <b>{{HanThanhToan}}</b></div>{{/HanThanhToan}}
""" + Bank + """
{{#GhiChuCuoi}}<p style="margin-top:14px">{{GhiChuCuoi}}</p>{{/GhiChuCuoi}}
""" + Sign + "</div>";

    private static readonly string Modern = """
<div style="font-family:Arial,Helvetica,sans-serif;font-size:13.5px;color:#1d2430;line-height:1.5">
<table style="width:100%;border-collapse:collapse;background:{{MauChuDao}};color:#fff"><tr>
<td style="padding:16px 18px;vertical-align:middle"><div style="font-size:12px;letter-spacing:.06em;text-transform:uppercase;opacity:.85">{{TenDoanhNghiep}}</div>
<div style="font-size:22px;font-weight:bold;margin-top:2px">{{TieuDe}}</div><div style="font-size:12.5px;opacity:.9">Số {{SoPhieu}} · Ngày {{NgayLap}}</div></td>
<td style="width:96px;padding:12px 16px;text-align:right;vertical-align:middle">{{Logo}}</td></tr></table>
<table style="width:100%;border-collapse:collapse;margin-top:14px"><tr>
<td style="width:50%;vertical-align:top;padding-right:12px"><div style="font-size:11.5px;color:#667085;text-transform:uppercase">Bên đề nghị</div>
<div style="font-weight:bold">{{TenDoanhNghiep}}</div>{{#MaSoThueDoanhNghiep}}<div>MST: {{MaSoThueDoanhNghiep}}</div>{{/MaSoThueDoanhNghiep}}
{{#DiaChiDoanhNghiep}}<div>{{DiaChiDoanhNghiep}}</div>{{/DiaChiDoanhNghiep}}{{#DienThoaiDoanhNghiep}}<div>ĐT: {{DienThoaiDoanhNghiep}}</div>{{/DienThoaiDoanhNghiep}}</td>
<td style="width:50%;vertical-align:top;padding-left:12px;border-left:3px solid {{MauChuDao}}"><div style="font-size:11.5px;color:#667085;text-transform:uppercase">Kính gửi</div>
<div style="font-weight:bold">{{TenKhachHang}}</div>{{#MaSoThue}}<div>MST: {{MaSoThue}}</div>{{/MaSoThue}}{{#DiaChi}}<div>{{DiaChi}}</div>{{/DiaChi}}</td></tr></table>
<p style="margin:14px 0 8px">{{LoiMoDau}}</p>
{{#NoiDung}}<div>Nội dung: <b>{{NoiDung}}</b></div>{{/NoiDung}}
{{ChiTiet}}
<table style="width:100%;border-collapse:collapse;margin-top:12px"><tr>
<td style="padding:12px 14px;background:#f4f6f9"><div style="color:#667085;font-size:12px">Số tiền đề nghị thanh toán</div>
<div style="font-size:24px;font-weight:bold;color:{{MauChuDao}}">{{SoTien}}</div><div style="font-style:italic;font-size:12.5px">{{SoTienBangChu}}</div></td>
<td style="width:40%;padding:12px 14px;background:#f4f6f9;text-align:right;vertical-align:top;font-size:12.5px">Tổng giá trị: {{TongTien}}{{#DaThanhToan}}<br>Đã thanh toán: {{DaThanhToan}}{{/DaThanhToan}}{{#HanThanhToan}}<br>Hạn thanh toán: <b>{{HanThanhToan}}</b>{{/HanThanhToan}}</td>
</tr></table>
""" + Bank + """
{{#GhiChuCuoi}}<p style="margin-top:14px;color:#475467">{{GhiChuCuoi}}</p>{{/GhiChuCuoi}}
""" + Sign + "</div>";

    private static readonly string Compact = """
<div style="font-family:Arial,Helvetica,sans-serif;font-size:13px;color:#111;line-height:1.45;max-width:520px;margin:0 auto">
<div style="text-align:center">{{Logo}}<div style="font-weight:bold;text-transform:uppercase">{{TenDoanhNghiep}}</div>
{{#MaSoThueDoanhNghiep}}<div style="font-size:12px">MST: {{MaSoThueDoanhNghiep}}</div>{{/MaSoThueDoanhNghiep}}
<div style="font-size:18px;font-weight:bold;margin:12px 0 2px;color:{{MauChuDao}}">{{TieuDe}}</div><div style="font-size:12px">Số {{SoPhieu}} · Ngày {{NgayLap}}</div></div>
<div style="margin-top:12px">Kính gửi: <b>{{TenKhachHang}}</b></div>
{{#NoiDung}}<div>Nội dung: {{NoiDung}}</div>{{/NoiDung}}
{{ChiTiet}}
<div style="text-align:center;margin:14px 0 6px"><div style="font-size:12px;color:#555">Số tiền cần thanh toán</div>
<div style="font-size:26px;font-weight:bold;color:{{MauChuDao}}">{{SoTien}}</div><div style="font-style:italic;font-size:12px">{{SoTienBangChu}}</div>
{{#HanThanhToan}}<div style="font-size:12px">Hạn thanh toán: {{HanThanhToan}}</div>{{/HanThanhToan}}</div>
<div style="text-align:center">{{QR}}</div>
<div style="text-align:center;font-size:12.5px">{{#NganHang}}{{NganHang}} · {{/NganHang}}{{#SoTaiKhoan}}STK <b>{{SoTaiKhoan}}</b>{{/SoTaiKhoan}}{{#SoTaiKhoanVA}} · VA <b>{{SoTaiKhoanVA}}</b>{{/SoTaiKhoanVA}}{{#ChuTaiKhoan}}<br>{{ChuTaiKhoan}}{{/ChuTaiKhoan}}<br>Nội dung: <b>{{NoiDungChuyenKhoan}}</b></div>
{{#GhiChuCuoi}}<p style="text-align:center;font-size:12px;color:#555;margin-top:12px">{{GhiChuCuoi}}</p>{{/GhiChuCuoi}}
</div>
""";

    public static readonly IReadOnlyList<PaymentRequestLibraryItem> Items =
    [
        new("CHUAN", "Mẫu chuẩn", "Phiếu A4 kiểu văn bản hành chính: thông tin hai bên, bảng chi tiết, số tiền bằng chữ, chỗ ký.", "#1f3a8a", Classic),
        new("HIEN-DAI", "Mẫu hiện đại", "Dải màu thương hiệu ở đầu trang, số tiền nổi bật, hai cột bên đề nghị và khách hàng.", "#0f766e", Modern),
        new("GON", "Mẫu gọn", "Khổ nhỏ, mã QR lớn ở giữa; hợp gửi qua Zalo hoặc in khổ A5.", "#b45309", Compact)
    ];

    public static PaymentRequestLibraryItem? Find(string? code) => Items.FirstOrDefault(i => string.Equals(i.Code, code, StringComparison.OrdinalIgnoreCase));
}

public static class PaymentRequestFields
{
    public static readonly IReadOnlyList<PaymentRequestField> All =
    [
        new("TenDoanhNghiep", "Tên doanh nghiệp (bên đề nghị)", "Công ty Của Bạn"),
        new("MaSoThueDoanhNghiep", "Mã số thuế doanh nghiệp", "0100000000"),
        new("DiaChiDoanhNghiep", "Địa chỉ doanh nghiệp", "Địa chỉ doanh nghiệp"),
        new("DienThoaiDoanhNghiep", "Điện thoại doanh nghiệp", "0900000000"),
        new("EmailDoanhNghiep", "Email doanh nghiệp", "lienhe@doanhnghiep.vn"),
        new("Logo", "Logo doanh nghiệp", "", Html: true),
        new("SoPhieu", "Số đơn / số phiếu thu", "DH0001"),
        new("NgayLap", "Ngày lập", "03/12/2026"),
        new("HanThanhToan", "Hạn thanh toán", "06/12/2026 17:00"),
        new("TenKhachHang", "Tên khách hàng", "Công ty TNHH Khách Hàng Mẫu"),
        new("MaSoThue", "Mã số thuế khách hàng", "0101234567"),
        new("DiaChi", "Địa chỉ khách hàng", "12 Nguyễn Trãi, Hà Nội"),
        new("DienThoai", "Điện thoại khách hàng", "0901234567"),
        new("Email", "Email khách hàng", "ketoan@khachhangmau.vn"),
        new("NoiDung", "Nội dung", "Thanh toán đơn hàng tháng này"),
        new("ChiTiet", "Bảng chi tiết hàng hóa / các đơn", "", Html: true),
        new("TongTien", "Tổng giá trị", "3.300.000 ₫"),
        new("DaThanhToan", "Đã thanh toán", "300.000 ₫"),
        new("SoTien", "Số tiền đề nghị thanh toán", "3.000.000 ₫"),
        new("SoTienBangChu", "Số tiền bằng chữ", "Ba triệu đồng"),
        new("NganHang", "Ngân hàng nhận tiền", "Vietcombank"),
        new("SoTaiKhoan", "Số tài khoản nhận tiền", "1234567890"),
        new("SoTaiKhoanVA", "Số tài khoản VA (tài khoản ảo của mã QR)", "VQRQMAU0001"),
        new("ChuTaiKhoan", "Chủ tài khoản", "CONG TY MAU"),
        new("NoiDungChuyenKhoan", "Nội dung chuyển khoản", "DH0001"),
        new("QR", "Mã QR thanh toán", "", Html: true),
        new("LinkThanhToan", "Link trang thanh toán", "", Html: true),
        new("TieuDe", "Tiêu đề phiếu", PaymentRequestLibrary.DefaultTitle),
        new("LoiMoDau", "Lời mở đầu", PaymentRequestLibrary.DefaultIntro),
        new("GhiChuCuoi", "Ghi chú cuối phiếu", PaymentRequestLibrary.DefaultFooter),
        new("ChucDanhKy", "Chức danh người ký", PaymentRequestLibrary.DefaultSignerTitle),
        new("NguoiKy", "Tên người ký", ""),
        new("MauChuDao", "Màu chủ đạo (mã màu)", "#1f3a8a")
    ];

    public static readonly IReadOnlySet<string> Keys = All.Select(f => f.Key).ToHashSet(StringComparer.Ordinal);

    /// <summary>The fields the analysis must find in an uploaded file (spec: tên khách hàng, mã số thuế, số tiền, nội dung, hạn thanh toán, QR).</summary>
    public static readonly IReadOnlyList<string> Required = ["TenKhachHang", "MaSoThue", "SoTien", "NoiDung", "HanThanhToan", "QR"];
}

public static partial class PaymentRequestRenderer
{
    [GeneratedRegex(@"\{\{\s*#\s*([A-Za-z]+)\s*\}\}(.*?)\{\{\s*/\s*\1\s*\}\}", RegexOptions.Singleline)]
    private static partial Regex SectionRegex();

    [GeneratedRegex(@"\{\{\s*([A-Za-z]+)\s*\}\}")]
    private static partial Regex FieldRegex();

    /// <summary>Escapes the HTML-special characters only (WebUtility.HtmlEncode also turns "á" into "&#225;", which is valid but bloats the sheet).</summary>
    public static string Encode(string? s) => string.IsNullOrEmpty(s) ? "" : s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;").Replace("'", "&#39;");

    public static IReadOnlyList<string> Placeholders(string html) =>
        FieldRegex().Matches(SectionRegex().Replace(html, m => m.Groups[2].Value)).Select(m => m.Groups[1].Value).Distinct().ToList();

    /// <summary>Text values are HTML-encoded; the logo, details table, QR and link are markup made here.</summary>
    public static Dictionary<string, string> Values(PaymentRequestData d, PaymentRequestTemplate t)
    {
        string E(string? s) => PaymentRequestRenderer.Encode(s);
        string Money(decimal v) => E(PaymentText.Money(v));
        var v = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["TenDoanhNghiep"] = E(d.Seller.Name),
            ["MaSoThueDoanhNghiep"] = E(d.Seller.TaxCode),
            ["DiaChiDoanhNghiep"] = E(d.Seller.Address),
            ["DienThoaiDoanhNghiep"] = E(d.Seller.Phone),
            ["EmailDoanhNghiep"] = E(d.Seller.Email),
            ["Logo"] = d.LogoDataUri is null ? "" : $"<img src=\"{E(d.LogoDataUri)}\" alt=\"\" style=\"max-width:80px;max-height:80px\">",
            ["SoPhieu"] = E(d.DocNo),
            ["NgayLap"] = E(d.CreatedUtc.AddHours(7).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)),
            ["HanThanhToan"] = d.DueUtc is { } due ? E(due.AddHours(7).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)) : "",
            ["TenKhachHang"] = E(d.BuyerName),
            ["MaSoThue"] = E(d.BuyerTaxCode),
            ["DiaChi"] = E(d.BuyerAddress),
            ["DienThoai"] = E(d.BuyerPhone),
            ["Email"] = E(d.BuyerEmail),
            ["NoiDung"] = E(d.Description),
            ["ChiTiet"] = t.ShowLines && d.Lines.Count > 0 ? LinesTable(d, t.EffectiveAccent) : "",
            ["TongTien"] = Money(d.Total),
            ["DaThanhToan"] = d.Paid > 0 ? Money(d.Paid) : "",
            ["SoTien"] = Money(d.Due),
            ["SoTienBangChu"] = E(VietnameseMoney.Words(d.Due)),
            ["NganHang"] = E(d.BankName),
            ["SoTaiKhoan"] = E(d.AccountNumber),
            ["SoTaiKhoanVA"] = E(d.VaAccount),
            ["ChuTaiKhoan"] = E(d.AccountName),
            ["NoiDungChuyenKhoan"] = E(OrderMath.TransferContent(d.DocNo)),
            ["QR"] = d.QrPayload is not null && d.Due > 0
                ? $"<div style=\"width:170px;height:170px;margin:0 auto\" data-prq-qr>{QrImage.Svg(d.QrPayload, 4).Replace("<svg ", "<svg style=\"width:100%;height:100%\" ", StringComparison.Ordinal)}</div>"
                : $"<div style=\"width:160px;margin:0 auto;padding:16px 8px;border:1px dashed #98a2b3;font-size:12px;color:#475467;text-align:center\" data-prq-qr-none>{(d.Due <= 0 ? "Đã thanh toán đủ" : "Mã QR chưa có hoặc đã hết hạn. Vui lòng liên hệ bên đề nghị để nhận mã mới.")}</div>",
            ["LinkThanhToan"] = d.PayUrl is null ? "" : $"<a href=\"{E(d.PayUrl)}\">{E(d.PayUrl)}</a>",
            ["TieuDe"] = E(t.EffectiveTitle),
            ["LoiMoDau"] = E(string.IsNullOrWhiteSpace(t.Intro) ? PaymentRequestLibrary.DefaultIntro : t.Intro),
            ["GhiChuCuoi"] = E(t.Footer is null ? PaymentRequestLibrary.DefaultFooter : t.Footer),
            ["ChucDanhKy"] = E(string.IsNullOrWhiteSpace(t.SignerTitle) ? PaymentRequestLibrary.DefaultSignerTitle : t.SignerTitle),
            ["NguoiKy"] = E(t.SignerName),
            ["MauChuDao"] = E(t.EffectiveAccent)
        };
        return v;
    }

    private static string LinesTable(PaymentRequestData d, string accent)
    {
        string E(string? s) => PaymentRequestRenderer.Encode(s);
        string N(decimal? v) => v is null ? "" : E(v.Value.ToString("#,##0.##", CultureInfo.GetCultureInfo("vi-VN")));
        const string th = "padding:6px 8px;border:1px solid #d0d5dd;text-align:left;font-weight:bold";
        const string td = "padding:5px 8px;border:1px solid #d0d5dd;vertical-align:top";
        var sb = new StringBuilder($"<table style=\"width:100%;border-collapse:collapse;margin-top:10px;font-size:13px\"><thead><tr style=\"background:{E(accent)}14\">");
        sb.Append($"<th style=\"{th};width:36px\">STT</th>");
        if (d.IsCollection) sb.Append($"<th style=\"{th}\">Đơn hàng</th><th style=\"{th}\">Ghi chú</th><th style=\"{th};text-align:right\">Còn nợ</th>");
        else sb.Append($"<th style=\"{th}\">Tên hàng hóa, dịch vụ</th><th style=\"{th}\">ĐVT</th><th style=\"{th};text-align:right\">SL</th><th style=\"{th};text-align:right\">Đơn giá</th><th style=\"{th};text-align:right\">Thành tiền</th>");
        sb.Append("</tr></thead><tbody>");
        var i = 0;
        foreach (var l in d.Lines)
        {
            sb.Append($"<tr><td style=\"{td}\">{++i}</td><td style=\"{td}\">{E(l.Name)}</td>");
            if (d.IsCollection) sb.Append($"<td style=\"{td}\">{E(l.Note)}</td>");
            else sb.Append($"<td style=\"{td}\">{E(l.Unit)}</td><td style=\"{td};text-align:right\">{N(l.Quantity)}</td><td style=\"{td};text-align:right\">{N(l.UnitPrice)}</td>");
            sb.Append($"<td style=\"{td};text-align:right\">{N(l.Amount)}</td></tr>");
        }
        return sb.Append("</tbody></table>").ToString();
    }

    /// <summary>Fills a (sanitised) template: {{#Field}}…{{/Field}} shows its content only when the field has a value; unknown fields are left empty.</summary>
    public static string Fill(string template, IReadOnlyDictionary<string, string> values)
    {
        var html = template;
        // Sections may be nested once (e.g. a section inside a section): two passes.
        for (var pass = 0; pass < 2; pass++)
            html = SectionRegex().Replace(html, m => values.TryGetValue(m.Groups[1].Value, out var v) && !string.IsNullOrWhiteSpace(v) ? m.Groups[2].Value : "");
        return FieldRegex().Replace(html, m => values.TryGetValue(m.Groups[1].Value, out var v) ? v : "");
    }

    public static string Render(PaymentRequestTemplate t, PaymentRequestData d) => Fill(PaymentRequestSanitizer.Clean(t.Body), Values(d, t));
}

/// <summary>
/// Templates uploaded by companies (or written by the analysis) are untrusted HTML shown on the portal's own origin and on the
/// public payment link: only formatting markup and inline styles stay; scripts, event handlers, forms, frames and external
/// resources are removed. Pictures only as data: URIs (the logo inside the uploaded file).
/// </summary>
public static class PaymentRequestSanitizer
{
    public const int MaxLength = 400_000;

    private static HtmlSanitizer Create()
    {
        var s = new HtmlSanitizer();
        s.AllowedSchemes.Clear();
        s.AllowedSchemes.Add("https");
        s.AllowedSchemes.Add("data");
        s.AllowedTags.Remove("form");
        s.AllowedTags.Remove("input");
        s.AllowedTags.Remove("button");
        s.AllowedTags.Remove("textarea");
        s.AllowedTags.Remove("select");
        s.AllowedTags.Remove("option");
        s.AllowedAttributes.Remove("id");
        s.AllowedCssProperties.Remove("position");
        s.UriAttributes.Add("src");
        // Remote pictures would let a template track who opens the payment request.
        s.FilterUrl += (_, e) =>
        {
            if (e.Tag?.TagName == "IMG" && !e.OriginalUrl.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase)) e.SanitizedUrl = null;
        };
        return s;
    }

    public static string Clean(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return "";
        if (html.Length > MaxLength) html = html[..MaxLength];
        return Create().Sanitize(html);
    }
}

public sealed class PaymentRequestInput
{
    public string? Name { get; set; }
    public string? LibraryCode { get; set; }
    public string? Title { get; set; }
    public string? AccentColor { get; set; }
    public string? Intro { get; set; }
    public string? Footer { get; set; }
    public string? SignerTitle { get; set; }
    public string? SignerName { get; set; }
    public bool ShowLines { get; set; } = true;
    public string? Html { get; set; }
}

public static partial class PaymentRequestRules
{
    public const int MaxFileBytes = 5 * 1024 * 1024;
    public const int MaxAnalysesPerDay = 15;

    public static readonly IReadOnlyDictionary<string, string> FileTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        [".xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        [".pdf"] = "application/pdf"
    };

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex ColorRegex();

    public static bool IsColor(string? value) => value is not null && ColorRegex().IsMatch(value);

    /// <summary>Custom templates allowed by the plan; library templates are not counted.</summary>
    public static int CustomLimit(TAPortal.Shared.ServicePlanTier? plan, bool unlimited) => unlimited ? int.MaxValue : Math.Max(0, plan?.CustomTemplates ?? 0);

    public static IEnumerable<(string Field, string Error)> Validate(PaymentRequestInput input, bool custom)
    {
        if (string.IsNullOrWhiteSpace(input.Name)) yield return (nameof(input.Name), "Vui lòng đặt tên mẫu.");
        else if (input.Name.Trim().Length > 120) yield return (nameof(input.Name), "Tên mẫu tối đa 120 ký tự.");
        if (!custom && PaymentRequestLibrary.Find(input.LibraryCode) is null) yield return (nameof(input.LibraryCode), "Chọn một mẫu trong thư viện.");
        if (!string.IsNullOrWhiteSpace(input.AccentColor) && !IsColor(input.AccentColor.Trim())) yield return (nameof(input.AccentColor), "Màu chủ đạo là mã màu dạng #1f3a8a.");
        if ((input.Title?.Length ?? 0) > 150) yield return (nameof(input.Title), "Tiêu đề tối đa 150 ký tự.");
        if ((input.Intro?.Length ?? 0) > 1000) yield return (nameof(input.Intro), "Lời mở đầu tối đa 1.000 ký tự.");
        if ((input.Footer?.Length ?? 0) > 1000) yield return (nameof(input.Footer), "Ghi chú cuối tối đa 1.000 ký tự.");
        if ((input.SignerTitle?.Length ?? 0) > 150) yield return (nameof(input.SignerTitle), "Chức danh tối đa 150 ký tự.");
        if ((input.SignerName?.Length ?? 0) > 150) yield return (nameof(input.SignerName), "Tên người ký tối đa 150 ký tự.");
        if (custom)
        {
            if (string.IsNullOrWhiteSpace(input.Html)) yield return (nameof(input.Html), "Nội dung mẫu đang trống.");
            else if (input.Html.Length > PaymentRequestSanitizer.MaxLength) yield return (nameof(input.Html), "Nội dung mẫu quá dài.");
        }
    }

    /// <summary>What still blocks approving a custom template: the amount and the QR must be placed; unknown fields are listed.</summary>
    public static IReadOnlyList<string> Problems(string? html)
    {
        var list = new List<string>();
        var used = PaymentRequestRenderer.Placeholders(html ?? "");
        if (!used.Contains("SoTien")) list.Add("Mẫu chưa có chỗ ghi số tiền ({{SoTien}}).");
        if (!used.Contains("QR")) list.Add("Mẫu chưa có chỗ đặt mã QR ({{QR}}).");
        var unknown = used.Where(u => !PaymentRequestFields.Keys.Contains(u)).ToList();
        if (unknown.Count > 0) list.Add("Mã không có trong danh sách trường: " + string.Join(", ", unknown.Select(u => "{{" + u + "}}")) + ".");
        return list;
    }

    public static string? Trim(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim() is var t && t.Length > max ? t[..max] : s.Trim();

    public static string? LogoDataUri(TAPortal.Integrations.Branding.LogoImage? logo) =>
        logo is null || logo.Data.Length == 0 ? null : $"data:{logo.ContentType};base64,{Convert.ToBase64String(logo.Data)}";
}

public interface IPaymentRequestTemplateStore
{
    Task<IReadOnlyList<PaymentRequestTemplate>> TemplatesAsync(Guid customerId);
    Task<PaymentRequestTemplate?> TemplateAsync(Guid customerId, Guid id);
    /// <summary>Custom templates (not deleted) of every workspace of the service account.</summary>
    Task<int> CustomCountAsync(Guid accountId);
    Task<Guid> CreateAsync(Guid customerId, PaymentRequestTemplate template, byte[]? sourceFile, string? sourceContentType, Guid actor);
    Task<bool> UpdateAsync(Guid customerId, PaymentRequestTemplate template, Guid actor);
    Task<bool> SetDefaultAsync(Guid customerId, Guid id, Guid actor);
    Task<bool> DeleteAsync(Guid customerId, Guid id, Guid actor);
    Task<(string FileName, string ContentType, byte[] Data)?> SourceAsync(Guid customerId, Guid id);
    Task<PaymentRequestSeller?> SellerAsync(Guid customerId);
}

public sealed class SqlPaymentRequestTemplateStore(IConfiguration configuration) : IPaymentRequestTemplateStore
{
    private SqlConnection Connection() => new(configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Configure Database__ConnectionString"));

    private const string Columns = "Id,Name,Kind,LibraryCode,Title,AccentColor,Intro,Footer,SignerTitle,SignerName,ShowLines,Html,SourceFileName,Status,AnalysisNote,AiModel,AiInputTokens,AiOutputTokens,AiCostUsd,IsDefault,CreatedAt,UpdatedAt";

    private static PaymentRequestTemplate Read(SqlDataReader r)
    {
        string? S(int i) => r.IsDBNull(i) ? null : r.GetString(i);
        return new(r.GetGuid(0), r.GetString(1), r.GetString(2), S(3), S(4), S(5), S(6), S(7), S(8), S(9), r.GetBoolean(10), S(11), S(12), r.GetString(13), S(14), S(15),
            r.IsDBNull(16) ? null : r.GetInt32(16), r.IsDBNull(17) ? null : r.GetInt32(17), r.IsDBNull(18) ? null : r.GetDecimal(18), r.GetBoolean(19),
            DateTime.SpecifyKind(r.GetDateTime(20), DateTimeKind.Utc), r.IsDBNull(21) ? null : DateTime.SpecifyKind(r.GetDateTime(21), DateTimeKind.Utc));
    }

    public async Task<IReadOnlyList<PaymentRequestTemplate>> TemplatesAsync(Guid customerId)
    {
        await using var cn = Connection();
        await cn.OpenAsync();
        await using var cmd = new SqlCommand($"SELECT {Columns} FROM dbo.PaymentRequestTemplates WHERE CustomerId=@c AND IsDeleted=0 ORDER BY IsDefault DESC, CreatedAt", cn);
        cmd.Parameters.AddWithValue("@c", customerId);
        var list = new List<PaymentRequestTemplate>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) list.Add(Read(r));
        return list;
    }

    public async Task<PaymentRequestTemplate?> TemplateAsync(Guid customerId, Guid id)
    {
        await using var cn = Connection();
        await cn.OpenAsync();
        await using var cmd = new SqlCommand($"SELECT {Columns} FROM dbo.PaymentRequestTemplates WHERE CustomerId=@c AND Id=@id AND IsDeleted=0", cn);
        cmd.Parameters.AddWithValue("@c", customerId);
        cmd.Parameters.AddWithValue("@id", id);
        await using var r = await cmd.ExecuteReaderAsync();
        return await r.ReadAsync() ? Read(r) : null;
    }

    public async Task<int> CustomCountAsync(Guid accountId)
    {
        await using var cn = Connection();
        await cn.OpenAsync();
        await using var cmd = new SqlCommand("""
SELECT COUNT(*) FROM dbo.PaymentRequestTemplates t JOIN dbo.Customers c ON c.Id=t.CustomerId
WHERE (c.Id=@a OR c.ServiceAccountId=@a) AND t.Kind='CUSTOM' AND t.IsDeleted=0
""", cn);
        cmd.Parameters.AddWithValue("@a", accountId);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    private static void Bind(SqlCommand cmd, PaymentRequestTemplate t)
    {
        object N(object? v) => v ?? DBNull.Value;
        cmd.Parameters.AddWithValue("@name", t.Name);
        cmd.Parameters.AddWithValue("@lib", N(t.LibraryCode));
        cmd.Parameters.AddWithValue("@title", N(t.Title));
        cmd.Parameters.AddWithValue("@color", N(t.AccentColor));
        cmd.Parameters.AddWithValue("@intro", N(t.Intro));
        cmd.Parameters.AddWithValue("@footer", N(t.Footer));
        cmd.Parameters.AddWithValue("@stitle", N(t.SignerTitle));
        cmd.Parameters.AddWithValue("@sname", N(t.SignerName));
        cmd.Parameters.AddWithValue("@lines", t.ShowLines);
        cmd.Parameters.Add("@html", System.Data.SqlDbType.NVarChar, -1).Value = N(t.Html);
        cmd.Parameters.AddWithValue("@status", t.Status);
        cmd.Parameters.AddWithValue("@note", N(PaymentRequestRules.Trim(t.AnalysisNote, 2000)));
        cmd.Parameters.AddWithValue("@model", N(t.AiModel));
        cmd.Parameters.AddWithValue("@in", N(t.AiInputTokens));
        cmd.Parameters.AddWithValue("@out", N(t.AiOutputTokens));
        cmd.Parameters.AddWithValue("@cost", N(t.AiCostUsd));
    }

    public async Task<Guid> CreateAsync(Guid customerId, PaymentRequestTemplate t, byte[]? sourceFile, string? sourceContentType, Guid actor)
    {
        var id = Guid.NewGuid();
        await using var cn = Connection();
        await cn.OpenAsync();
        await using var cmd = new SqlCommand("""
INSERT dbo.PaymentRequestTemplates(Id,CustomerId,Name,Kind,LibraryCode,Title,AccentColor,Intro,Footer,SignerTitle,SignerName,ShowLines,Html,SourceFileName,SourceContentType,SourceFile,
 Status,AnalysisNote,AiModel,AiInputTokens,AiOutputTokens,AiCostUsd,AnalyzedAt,IsDefault,CreatedBy)
VALUES(@id,@c,@name,@kind,@lib,@title,@color,@intro,@footer,@stitle,@sname,@lines,@html,@file,@type,@data,@status,@note,@model,@in,@out,@cost,
 CASE WHEN @model IS NULL THEN NULL ELSE SYSUTCDATETIME() END,
 CASE WHEN @status='READY' AND NOT EXISTS (SELECT 1 FROM dbo.PaymentRequestTemplates WITH (UPDLOCK,HOLDLOCK) WHERE CustomerId=@c AND IsDefault=1 AND IsDeleted=0) THEN 1 ELSE 0 END,@actor)
""", cn);
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@c", customerId);
        cmd.Parameters.AddWithValue("@kind", t.Kind);
        cmd.Parameters.AddWithValue("@file", (object?)t.SourceFileName ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@type", (object?)sourceContentType ?? DBNull.Value);
        cmd.Parameters.Add("@data", System.Data.SqlDbType.VarBinary, -1).Value = (object?)sourceFile ?? DBNull.Value;
        cmd.Parameters.AddWithValue("@actor", actor);
        Bind(cmd, t);
        await cmd.ExecuteNonQueryAsync();
        return id;
    }

    public async Task<bool> UpdateAsync(Guid customerId, PaymentRequestTemplate t, Guid actor)
    {
        await using var cn = Connection();
        await cn.OpenAsync();
        await using var cmd = new SqlCommand("""
UPDATE dbo.PaymentRequestTemplates SET Name=@name,LibraryCode=CASE WHEN Kind='LIBRARY' THEN @lib ELSE LibraryCode END,Title=@title,AccentColor=@color,Intro=@intro,
 Footer=@footer,SignerTitle=@stitle,SignerName=@sname,ShowLines=@lines,Html=CASE WHEN Kind='CUSTOM' THEN @html ELSE NULL END,Status=@status,AnalysisNote=@note,
 AnalyzedAt=CASE WHEN ISNULL(AiModel,'')<>ISNULL(@model,'') OR ISNULL(AiInputTokens,-1)<>ISNULL(@in,-1) THEN SYSUTCDATETIME() ELSE AnalyzedAt END,
 AiModel=@model,AiInputTokens=@in,AiOutputTokens=@out,AiCostUsd=@cost,
 -- Approving a template while the workspace has no default makes it the default (link sent to buyers uses it).
 IsDefault=CASE WHEN @status<>'READY' THEN 0 WHEN IsDefault=1 THEN 1
  WHEN NOT EXISTS (SELECT 1 FROM dbo.PaymentRequestTemplates d WITH (UPDLOCK,HOLDLOCK) WHERE d.CustomerId=@c AND d.IsDefault=1 AND d.IsDeleted=0 AND d.Id<>@id) THEN 1 ELSE 0 END,
 UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@actor
WHERE CustomerId=@c AND Id=@id AND IsDeleted=0
""", cn);
        cmd.Parameters.AddWithValue("@c", customerId);
        cmd.Parameters.AddWithValue("@id", t.Id);
        cmd.Parameters.AddWithValue("@actor", actor);
        Bind(cmd, t);
        return await cmd.ExecuteNonQueryAsync() == 1;
    }

    public async Task<bool> SetDefaultAsync(Guid customerId, Guid id, Guid actor)
    {
        await using var cn = Connection();
        await cn.OpenAsync();
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();
        await using var cmd = new SqlCommand("""
IF NOT EXISTS (SELECT 1 FROM dbo.PaymentRequestTemplates WITH (UPDLOCK,HOLDLOCK) WHERE CustomerId=@c AND Id=@id AND IsDeleted=0 AND Status='READY') BEGIN SELECT 0; RETURN; END
UPDATE dbo.PaymentRequestTemplates SET IsDefault=0,UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@actor WHERE CustomerId=@c AND IsDefault=1 AND Id<>@id;
UPDATE dbo.PaymentRequestTemplates SET IsDefault=1,UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@actor WHERE CustomerId=@c AND Id=@id;
SELECT 1;
""", cn, tx);
        cmd.Parameters.AddWithValue("@c", customerId);
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@actor", actor);
        var ok = Convert.ToInt32(await cmd.ExecuteScalarAsync()) == 1;
        await tx.CommitAsync();
        return ok;
    }

    public async Task<bool> DeleteAsync(Guid customerId, Guid id, Guid actor)
    {
        await using var cn = Connection();
        await cn.OpenAsync();
        // The uploaded file is cleared with the row (it may hold the company's documents); the row stays for the record.
        await using var cmd = new SqlCommand("UPDATE dbo.PaymentRequestTemplates SET IsDeleted=1,IsDefault=0,SourceFile=NULL,UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@actor WHERE CustomerId=@c AND Id=@id AND IsDeleted=0", cn);
        cmd.Parameters.AddWithValue("@c", customerId);
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@actor", actor);
        return await cmd.ExecuteNonQueryAsync() == 1;
    }

    public async Task<(string FileName, string ContentType, byte[] Data)?> SourceAsync(Guid customerId, Guid id)
    {
        await using var cn = Connection();
        await cn.OpenAsync();
        await using var cmd = new SqlCommand("SELECT SourceFileName,SourceContentType,SourceFile FROM dbo.PaymentRequestTemplates WHERE CustomerId=@c AND Id=@id AND IsDeleted=0 AND SourceFile IS NOT NULL", cn);
        cmd.Parameters.AddWithValue("@c", customerId);
        cmd.Parameters.AddWithValue("@id", id);
        await using var r = await cmd.ExecuteReaderAsync();
        if (!await r.ReadAsync()) return null;
        return (r.IsDBNull(0) ? "mau-phieu" : r.GetString(0), r.IsDBNull(1) ? "application/octet-stream" : r.GetString(1), (byte[])r[2]);
    }

    public async Task<PaymentRequestSeller?> SellerAsync(Guid customerId)
    {
        await using var cn = Connection();
        await cn.OpenAsync();
        await using var cmd = new SqlCommand("SELECT Name,TaxCode,Address,Phone,Email FROM dbo.Customers WHERE Id=@c AND IsDeleted=0", cn);
        cmd.Parameters.AddWithValue("@c", customerId);
        await using var r = await cmd.ExecuteReaderAsync();
        if (!await r.ReadAsync()) return null;
        string? S(int i) => r.IsDBNull(i) ? null : r.GetString(i);
        return new(r.GetString(0), S(1), S(2), S(3), S(4));
    }
}
