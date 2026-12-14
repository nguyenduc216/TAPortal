namespace TACustomerPortal.Web.Models;

/// <summary>One thing to check inside a setup step (e.g. "Logo doanh nghiệp").</summary>
public sealed record SetupCheck(string Label, bool Done);

/// <summary>
/// One step of the first setup shown on the overview. The link opens the page where the step is done; that page shows its
/// own step-by-step guide (cp-tour.js) the first time it is opened.
/// </summary>
public sealed record SetupStep(string Key, string Icon, string Title, string Hint, string Controller, string Action, IReadOnlyList<SetupCheck> Checks)
{
    public bool Done => Checks.All(c => c.Done);
}

/// <summary>
/// First setup (operator 2026-11-30): company details (name, logo, tax code, own password) → bank account → e-invoice
/// account → first order. Shown on the overview until every step is done.
/// </summary>
public sealed record SetupProgress(IReadOnlyList<SetupStep> Steps)
{
    public bool AllDone => Steps.All(s => s.Done);
    public int DoneCount => Steps.Count(s => s.Done);
    /// <summary>The first step not done yet: highlighted as the one to do now.</summary>
    public SetupStep? Next => Steps.FirstOrDefault(s => !s.Done);

    /// <summary>
    /// <paramref name="zaloFollowed"/>: null when Hóa đơn tự động has no Zalo OA yet (the step is left out); otherwise whether
    /// the signed-in user's phone follows it and was shared from Zalo (operator 2026-12-01: step 1).
    /// </summary>
    public static SetupProgress Build(bool hasName, bool hasTaxCode, bool hasLogo, bool ownPassword, bool hasBank,
        bool invoiceConnected, bool invoiceTemplate, bool hasOrder, bool? zaloFollowed = null, IReadOnlyList<SetupCheck>? legal = null) => new(
    [
        // Operator 2026-12-14: the legal confirmations (Zalo OTP) come first, before anything is connected; left out while
        // the confirmations are not set up.
        .. legal is { Count: > 0 }
            ? new[] { new SetupStep("legal", "shield-check", "Xác nhận pháp lý", "Đọc và xác nhận ủy quyền, thỏa thuận bằng mã OTP gửi qua Zalo", "Consents", "Index", legal) }
            : [],
        .. zaloFollowed is bool followed
            ? new[] { new SetupStep("zalo", "qrcode", "Quan tâm Zalo OA", "Quan tâm Zalo OA của T.A và xác minh số điện thoại để nhận thông tin từ Hóa đơn tự động", "Notifications", "Index",
                [new("Quan tâm Zalo OA và xác minh số điện thoại", followed)]) }
            : [],
        new("company", "building", "Thông tin doanh nghiệp", "Tên, mã số thuế, logo và mật khẩu riêng", "Profile", "Company",
            [new("Tên doanh nghiệp", hasName), new("Mã số thuế", hasTaxCode), new("Logo doanh nghiệp", hasLogo), new("Đổi mật khẩu lần đầu", ownPassword)]),
        new("bank", "building-bank", "Tài khoản ngân hàng", "Liên kết tài khoản nhận tiền của doanh nghiệp", "Banks", "Index",
            [new("Tài khoản nhận tiền đang hoạt động", hasBank)]),
        new("einvoice", "file-text", "Tài khoản hóa đơn điện tử", "Kết nối phần mềm hóa đơn và chọn mẫu", "EInvoice", "Index",
            [new("Kết nối tài khoản hóa đơn", invoiceConnected), new("Chọn mẫu số, ký hiệu hóa đơn", invoiceTemplate)]),
        new("order", "qrcode", "Đơn hàng đầu tiên", "Tạo đơn và mã QR gửi khách thanh toán", "Orders", "Create",
            [new("Tạo đơn hàng đầu tiên", hasOrder)]),
    ]);
}
