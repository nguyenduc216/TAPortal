using System.Text.Json;

namespace TAPortal.Integrations.Notifications;

// Standard ZNS templates (operator 2026-12-01): a company on Hóa đơn tự động registers ZNS templates on its own Zalo OA.
// Hóa đơn tự động publishes one standard template per kind of message (title, paragraphs, table rows, button, parameters
// with the ZBS parameter type, length and sample, and a note for Zalo's reviewer), so the company copies it into ZBS and
// the parameter names already match the data the system sends. Only the payment template is sent today; the QR and the
// e-invoice templates can be registered ahead (Zalo takes days to approve) and are sent in a later release.

/// <summary>
/// One template parameter. <paramref name="ZbsKind"/>: the "Cài đặt kỹ thuật" to pick in ZBS (with its max length);
/// <paramref name="DataType"/>: ZBS data type (string / number / date); <paramref name="Value"/>: the placeholder the
/// system fills (null while the message kind is not sent yet).
/// </summary>
public sealed record ZnsParam(string Name, string Meaning, string ZbsKind, int MaxLength, string DataType, string Sample, string? Value);

/// <summary>A table row of the template: label on the left, the parameter on the right, optional fixed text after it.</summary>
public sealed record ZnsRow(string Label, string Param, string? Suffix = null);

/// <param name="Code">Stable code of the message kind.</param>
/// <param name="Name">Suggested template name in ZBS (no accents, as ZBS lists it).</param>
/// <param name="ButtonUrl">Button link; "{host}" is the address of Hóa đơn tự động, "&lt;pay_token&gt;" a parameter.</param>
public sealed record ZnsStandardTemplate(string Code, string Label, string When, string Name, string Title, IReadOnlyList<string> Paragraphs,
    IReadOnlyList<ZnsRow> Rows, string? ButtonLabel, string? ButtonUrl, IReadOnlyList<ZnsParam> Params, string ReviewNote, bool SendsNow)
{
    /// <summary>The "Tham số mẫu ZNS (JSON)" value for this template; null while the system does not send it yet.</summary>
    public string? TemplateDataJson => SendsNow ? JsonSerializer.Serialize(Params.ToDictionary(p => p.Name, p => p.Value!),
        new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) : null;
}

public static class ZnsStandardTemplates
{
    public const string PaymentCode = "PAYMENT", QrCode = "ORDER_QR", InvoiceCode = "INVOICE_ISSUED";

    private static ZnsParam CustomerName(string? value) => new("customer_name", "Tên khách hàng trên đơn (không có tên thì \"Quý khách\")", "Tên khách hàng", 30, "string", "Nguyễn Văn An", value);
    private static ZnsParam ShopName(string? value) => new("shop_name", "Tên doanh nghiệp của bạn", "Tên sản phẩm / Thương hiệu", 200, "string", "Cửa hàng Minh Phát", value);
    private static ZnsParam OrderCode(string? value) => new("order_code", "Mã đơn hàng", "Mã số", 30, "string", "DH2612010015", value);

    public static readonly ZnsStandardTemplate Payment = new(PaymentCode, "Xác nhận thanh toán đơn hàng", "Khi đơn hàng nhận tiền (đủ hoặc một phần)",
        "Xac nhan thanh toan don hang", "Xác nhận thanh toán",
        ["Xin chào <customer_name>, <shop_name> đã nhận được thanh toán cho đơn hàng của quý khách.", "Cảm ơn quý khách đã mua hàng."],
        [new("Mã đơn hàng", "order_code"), new("Số tiền nhận", "amount", " VNĐ"), new("Đã thanh toán", "paid_total", " VNĐ"),
         new("Tổng đơn hàng", "order_total", " VNĐ"), new("Trạng thái", "status"), new("Thời gian", "paid_time")],
        null, null,
        [
            CustomerName("{customer_name}"), ShopName("{shop_name}"), OrderCode("{order_no}"),
            new("amount", "Số tiền của lần thanh toán này", "Số lượng / Số tiền", 20, "number", "1.250.000", "{amount_number}"),
            new("paid_total", "Tổng đã thanh toán cho đơn", "Số lượng / Số tiền", 20, "number", "1.250.000", "{paid_number}"),
            new("order_total", "Tổng tiền đơn hàng", "Số lượng / Số tiền", 20, "number", "1.250.000", "{total_number}"),
            new("status", "Trạng thái đơn: Đã thanh toán / Thanh toán một phần", "Trạng thái giao dịch", 30, "string", "Đã thanh toán", "{status}"),
            new("paid_time", "Thời điểm nhận tiền (giờ Việt Nam)", "Thời gian", 20, "date", "09:30:00 01/12/2026", "{paid_time}"),
        ],
        "Tin giao dịch gửi tự động cho khách hàng ngay khi doanh nghiệp nhận được chuyển khoản cho đơn hàng của khách, xác nhận số tiền đã nhận và trạng thái đơn. Khách hàng đã cung cấp số điện thoại khi đặt hàng.",
        SendsNow: true);

    public static readonly ZnsStandardTemplate OrderQr = new(QrCode, "Mã QR thanh toán đơn hàng", "Khi tạo mã QR thanh toán cho đơn hàng",
        "Thong tin QR thanh toan don hang", "Mã QR thanh toán đơn hàng",
        ["Xin chào quý khách <customer_name>, cửa hàng <shop_name> đã tạo mã QR thanh toán cho đơn hàng của bạn. Bấm nút bên dưới để mở mã QR và chuyển khoản bằng ứng dụng ngân hàng.",
         "Vui lòng chuyển đúng số tiền và nội dung để đơn hàng được xác nhận tự động."],
        [new("Mã đơn hàng", "order_code"), new("Số tiền", "amount", " VNĐ"), new("Nội dung CK", "transfer_note"), new("Hạn thanh toán", "expire_time")],
        "Xem mã QR thanh toán", "https://{host}/pay/<pay_token>",
        [
            CustomerName(null), ShopName(null), OrderCode(null),
            new("amount", "Số tiền cần thanh toán", "Số lượng / Số tiền", 20, "number", "1.250.000", null),
            new("transfer_note", "Nội dung chuyển khoản", "Mã số", 30, "string", "DH2612010015", null),
            new("expire_time", "Hạn thanh toán của mã QR", "Thời gian", 20, "date", "23:59:00 02/12/2026", null),
            new("pay_token", "Mã trang thanh toán của đơn (gắn vào link nút bấm)", "URL", 200, "string", "x7Kp2QmZ9aLw4RtB", null),
        ],
        "Tin gửi cho khách hàng ngay khi cửa hàng tạo mã QR thanh toán cho đơn hàng. Nút mở trang thanh toán của đúng đơn hàng, hiển thị mã QR chuyển khoản (số tiền, nội dung chuyển khoản) và trạng thái thanh toán. Khách hàng đã cung cấp số điện thoại khi đặt hàng.",
        SendsNow: false);

    public static readonly ZnsStandardTemplate InvoiceIssued = new(InvoiceCode, "Thông báo đã xuất hóa đơn điện tử", "Khi hóa đơn điện tử của đơn hàng được xuất",
        "Thong bao xuat hoa don dien tu", "Hóa đơn điện tử đã được xuất",
        ["Xin chào <customer_name>, <shop_name> đã xuất hóa đơn điện tử cho đơn hàng của quý khách.",
         "Quý khách dùng mã tra cứu để xem và tải hóa đơn trên trang tra cứu hóa đơn điện tử của người bán."],
        [new("Mã đơn hàng", "order_code"), new("Số hóa đơn", "invoice_no"), new("Ký hiệu", "invoice_series"), new("Ngày xuất", "invoice_date"),
         new("Tổng tiền", "invoice_total", " VNĐ"), new("Mã tra cứu", "lookup_code")],
        "Xem đơn hàng", "https://{host}/pay/<pay_token>",
        [
            CustomerName(null), ShopName(null), OrderCode(null),
            new("invoice_no", "Số hóa đơn", "Mã số", 30, "string", "00000125", null),
            new("invoice_series", "Ký hiệu hóa đơn", "Mã số", 30, "string", "1C26TMP", null),
            new("invoice_date", "Thời điểm xuất hóa đơn", "Thời gian", 20, "date", "10:15:00 01/12/2026", null),
            new("invoice_total", "Tổng tiền thanh toán trên hóa đơn", "Số lượng / Số tiền", 20, "number", "1.250.000", null),
            new("lookup_code", "Mã tra cứu hóa đơn", "Mã số", 30, "string", "A1B2C3D4E5", null),
            new("pay_token", "Mã trang đơn hàng (gắn vào link nút bấm)", "URL", 200, "string", "x7Kp2QmZ9aLw4RtB", null),
        ],
        "Tin giao dịch gửi tự động cho khách hàng khi doanh nghiệp xuất hóa đơn điện tử cho đơn hàng đã mua, kèm số hóa đơn và mã tra cứu để khách xem hóa đơn. Khách hàng đã cung cấp số điện thoại khi đặt hàng.",
        SendsNow: false);

    public static readonly IReadOnlyList<ZnsStandardTemplate> All = [Payment, OrderQr, InvoiceIssued];
}

/// <summary>A value the system fills in a payment template: its placeholder and what it means.</summary>
public sealed record ZnsValue(string Code, string Label, string Sample);

/// <summary>One parameter of the company's template and the value chosen for it (null: none fits, the company picks one).</summary>
public sealed record ZnsMatchRow(ZaloTemplateParam Param, string? Value, string? Warning);

/// <summary>How a template read from Zalo maps onto the system's data; <see cref="Json"/> is ready when every parameter has a value.</summary>
public sealed record ZnsMatch(IReadOnlyList<ZnsMatchRow> Rows, IReadOnlyList<string> Problems)
{
    public string? Json => Rows.Count > 0 && Rows.All(r => r.Value is not null)
        ? JsonSerializer.Serialize(Rows.ToDictionary(r => r.Param.Name, r => r.Value!), new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping })
        : null;
}

/// <summary>The result of "Kiểm tra mẫu với Zalo" on the Zalo OA card.</summary>
public sealed record ZaloTemplateCheck(string TemplateId, ZaloTemplateInfo? Info, ZnsMatch? Match, string? Error);

/// <summary>
/// Maps the parameters of a company's own ZNS template (read from Zalo) onto the data of a payment (operator 2026-12-01,
/// step 2): the company's current mapping first, then the standard names, then common names (English or Vietnamese
/// without accents). NUMBER parameters get numbers without "₫" and DATE parameters "HH:mm:ss dd/MM/yyyy".
/// </summary>
public static class ZnsTemplateMatcher
{
    public static readonly IReadOnlyList<ZnsValue> PaymentValues =
    [
        new("{customer_name}", "Tên khách hàng (\"Quý khách\" khi trống, tối đa 30 ký tự)", "Nguyễn Văn An"),
        new("{shop_name}", "Tên doanh nghiệp bạn", "Cửa hàng Minh Phát"),
        new("{order_no}", "Mã đơn hàng", "DH2612010015"),
        new("{amount_number}", "Số tiền lần này (số, không kèm ₫)", "1.250.000"),
        new("{paid_number}", "Tổng đã thanh toán (số)", "1.250.000"),
        new("{total_number}", "Tổng tiền đơn hàng (số)", "2.500.000"),
        new("{amount}", "Số tiền lần này (kèm ₫)", "1.250.000 ₫"),
        new("{paid}", "Tổng đã thanh toán (kèm ₫)", "1.250.000 ₫"),
        new("{total}", "Tổng tiền đơn hàng (kèm ₫)", "2.500.000 ₫"),
        new("{status}", "Trạng thái đơn", "Thanh toán một phần"),
        new("{paid_time}", "Thời điểm nhận tiền (dạng Thời gian của Zalo)", "09:30:00 01/12/2026"),
        new("{time}", "Thời điểm nhận tiền (dd/MM/yyyy HH:mm)", "01/12/2026 09:30"),
    ];

    private enum Kind { Customer, Shop, Order, Amount, Paid, Total, Status, Time }

    private static readonly Dictionary<string, Kind> Names = new(StringComparer.Ordinal)
    {
        ["customer_name"] = Kind.Customer, ["customer"] = Kind.Customer, ["name"] = Kind.Customer, ["buyer"] = Kind.Customer, ["buyer_name"] = Kind.Customer,
        ["full_name"] = Kind.Customer, ["fullname"] = Kind.Customer, ["ten_khach_hang"] = Kind.Customer, ["ten_kh"] = Kind.Customer, ["khach_hang"] = Kind.Customer, ["ten_khach"] = Kind.Customer,
        ["shop_name"] = Kind.Shop, ["shop"] = Kind.Shop, ["company"] = Kind.Shop, ["company_name"] = Kind.Shop, ["store"] = Kind.Shop, ["store_name"] = Kind.Shop,
        ["ten_cua_hang"] = Kind.Shop, ["ten_cong_ty"] = Kind.Shop, ["cua_hang"] = Kind.Shop, ["brand"] = Kind.Shop,
        ["order_code"] = Kind.Order, ["order_no"] = Kind.Order, ["order_id"] = Kind.Order, ["order"] = Kind.Order, ["order_number"] = Kind.Order,
        ["ma_don"] = Kind.Order, ["ma_don_hang"] = Kind.Order, ["don_hang"] = Kind.Order,
        ["amount"] = Kind.Amount, ["so_tien"] = Kind.Amount, ["money"] = Kind.Amount, ["payment_amount"] = Kind.Amount, ["paid_amount"] = Kind.Amount,
        ["transfer_amount"] = Kind.Amount, ["so_tien_nhan"] = Kind.Amount,
        ["paid_total"] = Kind.Paid, ["paid"] = Kind.Paid, ["total_paid"] = Kind.Paid, ["da_thanh_toan"] = Kind.Paid, ["so_tien_da_tra"] = Kind.Paid,
        ["order_total"] = Kind.Total, ["total"] = Kind.Total, ["total_amount"] = Kind.Total, ["tong_tien"] = Kind.Total, ["order_amount"] = Kind.Total,
        ["status"] = Kind.Status, ["order_status"] = Kind.Status, ["payment_status"] = Kind.Status, ["trang_thai"] = Kind.Status,
        ["paid_time"] = Kind.Time, ["time"] = Kind.Time, ["date"] = Kind.Time, ["payment_time"] = Kind.Time, ["payment_date"] = Kind.Time, ["transfer_time"] = Kind.Time,
        ["thoi_gian"] = Kind.Time, ["ngay"] = Kind.Time, ["ngay_thanh_toan"] = Kind.Time,
    };

    private static string Value(Kind kind, bool number, bool date) => kind switch
    {
        Kind.Customer => "{customer_name}",
        Kind.Shop => "{shop_name}",
        Kind.Order => "{order_no}",
        Kind.Amount => number ? "{amount_number}" : "{amount}",
        Kind.Paid => number ? "{paid_number}" : "{paid}",
        Kind.Total => number ? "{total_number}" : "{total}",
        Kind.Status => "{status}",
        _ => date ? "{paid_time}" : "{time}",
    };

    private static readonly IReadOnlyDictionary<string, string> MoneyNumber = new Dictionary<string, string>
    {
        ["{amount}"] = "{amount_number}", ["{paid}"] = "{paid_number}", ["{total}"] = "{total_number}"
    };

    public static ZnsMatch Match(ZaloTemplateInfo info, IReadOnlyDictionary<string, string>? current)
    {
        var rows = new List<ZnsMatchRow>();
        foreach (var p in info.Params)
        {
            bool number = p.Type == "NUMBER", date = p.Type == "DATE";
            string? value = null, warning = null;
            if (current is not null && current.TryGetValue(p.Name, out var kept) && !string.IsNullOrWhiteSpace(kept)) value = kept;
            else if (Names.TryGetValue(p.Name.Trim().ToLowerInvariant(), out var kind)) value = Value(kind, number, date);
            if (value is not null && number && MoneyNumber.TryGetValue(value, out var plain))
            {
                value = plain;
                warning = "Tham số kiểu số: đã đổi sang số tiền không kèm ₫.";
            }
            if (value is not null && date && value != "{paid_time}") warning ??= "Tham số kiểu thời gian nên dùng \"Thời điểm nhận tiền (dạng Thời gian của Zalo)\".";
            if (value is "{shop_name}" && p.MaxLength is < 200) warning ??= $"Tên doanh nghiệp dài hơn {p.MaxLength} ký tự sẽ bị Zalo từ chối.";
            rows.Add(new(p, value, warning));
        }
        var problems = new List<string>();
        if (!info.Approved) problems.Add($"Mẫu đang ở trạng thái \"{info.StatusLabel}\": chỉ gửi được khi Zalo đã duyệt." + (info.Reason is { Length: > 0 } why ? $" Lý do: {why}" : ""));
        if (info.Params.Count == 0) problems.Add("Zalo không trả về tham số nào cho mẫu này.");
        var missing = rows.Where(r => r.Value is null).Select(r => r.Param.Name).ToList();
        if (missing.Count > 0) problems.Add("Chọn dữ liệu cho tham số: " + string.Join(", ", missing) + ".");
        return new(rows, problems);
    }
}
