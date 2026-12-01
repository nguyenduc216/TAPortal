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
