using TAPortal.Integrations.Tingee;

namespace TACustomerPortal.Web.Models;

/// <summary>How an account of one type is linked at one bank, as the customer sees it.</summary>
public enum BankLinkSetup
{
    /// <summary>Linked on the spot: details + OTP in the linking window.</summary>
    Direct,
    /// <summary>Confirmed by the customer in the bank's own app or website; the result arrives a moment later.</summary>
    BankApp,
    /// <summary>Something must be registered at the bank first (VIB "nhận loa", MSB virtual account).</summary>
    AtBank,
    /// <summary>Hóa đơn tự động's support must configure the account first.</summary>
    ByTA,
    NotSupported
}

public sealed record BankLinkCell(string AccountType, BankLinkSetup Setup, bool Root, bool Va, bool DynamicQr, string? Note);

public sealed record BankLinkGuideRow(TingeeBank Bank, IReadOnlyList<BankLinkCell> Cells);

/// <summary>
/// "Ngân hàng nào phù hợp?" on the bank-link page (operator 2026-12-01): per bank and account type, whether it links on the
/// spot or needs a preparation, whether payments can be received on the root account, a virtual account (VA) and dynamic QR.
/// Root / VA / QR come from <see cref="TingeeBankCatalog"/>; the setup column from the partner's docs (v1.2.4, "Lưu ý quan
/// trọng" + create-va, read 2026-12-01). Texts are partner-neutral.
/// </summary>
public static class BankLinkGuide
{
    private static readonly Dictionary<string, (BankLinkSetup Personal, BankLinkSetup Household, BankLinkSetup Business)> Setup = new()
    {
        ["VCB"] = (BankLinkSetup.BankApp, BankLinkSetup.ByTA, BankLinkSetup.ByTA),
        ["BIDV"] = (BankLinkSetup.Direct, BankLinkSetup.Direct, BankLinkSetup.ByTA),
        ["CTG"] = (BankLinkSetup.Direct, BankLinkSetup.Direct, BankLinkSetup.ByTA),
        ["MBB"] = (BankLinkSetup.Direct, BankLinkSetup.Direct, BankLinkSetup.ByTA),
        ["VPB"] = (BankLinkSetup.Direct, BankLinkSetup.ByTA, BankLinkSetup.ByTA),
        ["ACB"] = (BankLinkSetup.Direct, BankLinkSetup.ByTA, BankLinkSetup.ByTA),
        ["OCB"] = (BankLinkSetup.Direct, BankLinkSetup.Direct, BankLinkSetup.ByTA),
        ["TPB"] = (BankLinkSetup.BankApp, BankLinkSetup.BankApp, BankLinkSetup.BankApp),
        ["STB"] = (BankLinkSetup.Direct, BankLinkSetup.Direct, BankLinkSetup.NotSupported),
        ["VIB"] = (BankLinkSetup.AtBank, BankLinkSetup.AtBank, BankLinkSetup.ByTA),
        ["MSB"] = (BankLinkSetup.AtBank, BankLinkSetup.AtBank, BankLinkSetup.AtBank),
        ["PGB"] = (BankLinkSetup.Direct, BankLinkSetup.Direct, BankLinkSetup.Direct),
        ["COOPBANK"] = (BankLinkSetup.Direct, BankLinkSetup.Direct, BankLinkSetup.Direct),
    };

    private static readonly Dictionary<string, string> Notes = new()
    {
        ["VCB"] = "Cá nhân xác nhận trên VCB Digibank. Hộ kinh doanh và doanh nghiệp cần bộ phận hỗ trợ cấu hình trước.",
        ["BIDV"] = "Doanh nghiệp: tên hiển thị phải bắt đầu bằng đúng tên đã đăng ký tại BIDV.",
        ["CTG"] = "Số điện thoại phải là số đăng ký với VietinBank. VietinBank không gửi nội dung chuyển khoản trong thông báo.",
        ["MBB"] = "Doanh nghiệp: ô giấy tờ nhập mã số thuế, cần bộ phận hỗ trợ cấu hình trước. Hộ kinh doanh: nên liên kết thử trước.",
        ["VPB"] = "Hộ kinh doanh và doanh nghiệp cần bộ phận hỗ trợ cấu hình trước.",
        ["ACB"] = "Hộ kinh doanh và doanh nghiệp cần bộ phận hỗ trợ cấu hình trước và mã người dùng ACB.",
        ["OCB"] = "Doanh nghiệp cần bộ phận hỗ trợ cấu hình trước.",
        ["TPB"] = "Đăng nhập TPBank (doanh nghiệp: TPBank BIZ) để xác nhận; kết quả báo về sau ít phút. Cá nhân, hộ kinh doanh chỉ nhận trên tài khoản gốc.",
        ["STB"] = "Chưa hỗ trợ tài khoản doanh nghiệp.",
        ["VIB"] = "Đăng ký \"nhận loa\" trên VIB iBusiness trước khi liên kết. Doanh nghiệp còn cần bộ phận hỗ trợ cấu hình trước.",
        ["MSB"] = "Khai báo số tài khoản ảo (VA) tại MSB trước, rồi nhập số VA đó khi liên kết.",
        ["PGB"] = "Chỉ nhận trên tài khoản gốc, không có VA.",
        ["COOPBANK"] = "Chỉ nhận trên tài khoản gốc, không có VA.",
    };

    public static string? Note(TingeeBank bank) => Notes.GetValueOrDefault(bank.Code);

    public static IReadOnlyList<BankLinkGuideRow> Rows() => TingeeBankCatalog.Banks.Select(b => new BankLinkGuideRow(b,
        TingeeAccountTypes.All.Select(t =>
        {
            var (p, h, d) = Setup.GetValueOrDefault(b.Code, (BankLinkSetup.Direct, BankLinkSetup.Direct, BankLinkSetup.Direct));
            var setup = t == TingeeAccountTypes.Personal ? p : t == TingeeAccountTypes.Household ? h : d;
            if (!b.AccountTypes.Contains(t)) setup = BankLinkSetup.NotSupported;
            if (setup == BankLinkSetup.NotSupported) return new BankLinkCell(t, setup, false, false, false, null);
            var rule = b.Rule(t);
            return new BankLinkCell(t, setup, rule.SupportsRootNotify || !rule.VaSupported, rule.VaSupported, rule.SupportsDynamicQr, rule.Note);
        }).ToList())).ToList();

    public static (string Label, string Css) Label(BankLinkSetup setup) => setup switch
    {
        BankLinkSetup.Direct => ("Tự liên kết ngay", "cp-badge--green"),
        BankLinkSetup.BankApp => ("Xác nhận trên app ngân hàng", "cp-badge--blue"),
        BankLinkSetup.AtBank => ("Đăng ký trước tại ngân hàng", "cp-badge--gold"),
        BankLinkSetup.ByTA => ("Cần cấu hình trước", "cp-badge--gold"),
        _ => ("Chưa hỗ trợ", "cp-badge--soft"),
    };
}
