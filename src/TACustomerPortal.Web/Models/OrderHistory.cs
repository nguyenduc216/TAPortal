using TACustomerPortal.Web.Services;
using TAPortal.Integrations;


namespace TACustomerPortal.Web.Models;

/// <summary>One line of an order's history: when, what, who, a short detail and, for a message, the text that was sent.</summary>
public sealed record OrderHistoryItem(DateTime At, string Icon, string Title, string Who, string? Detail, string? Content, bool Failed);

/// <summary>
/// The order's history (operator 2026-12-02: "ai là người tạo đơn, tạo khi nào … OA đã gửi tin nhắn cho khách chưa, nội dung
/// là gì"), newest first: creation, QR, payments (bank and by hand), messages to the buyer (Zalo OA chat, email, ZNS) with
/// their text, e-invoice, cancellation. Entries logged from 2026-12-02 carry who did them and the exact text; Zalo chat sends
/// from before then show the time only.
/// </summary>
public static class OrderHistory
{
    public const string System = "Hệ thống";

    public static IReadOnlyList<OrderHistoryItem> Build(Order o, OrderActivity activity, OrderHistoryData data)
    {
        var items = new List<OrderHistoryItem>
        {
            new(o.CreatedAt, "file-invoice", "Tạo đơn hàng", data.CreatedBy ?? "—", $"Số tiền {PaymentText.Money(o.Amount)}", null, false),
        };
        foreach (var e in data.Events)
        {
            var who = e.ActorName ?? e.Actor ?? System;
            if (e.ActorName is not null && e.Actor is not null) who = $"{e.ActorName} ({e.Actor})";
            var to = e.Recipient is { Length: > 0 } r ? $"Tới {r}" : null;
            items.Add(e.Kind switch
            {
                OrderEventKinds.SalePage => new(e.At, "package", "Khách tự đặt mua qua trang bán hàng", e.Recipient is { Length: > 0 } buyer ? $"SĐT {buyer}" : who, e.Content, null, false),
                OrderEventKinds.BuyerWantsInvoice => new(e.At, "file-text", "Người mua chọn xuất hóa đơn", e.Recipient is { Length: > 0 } b1 ? $"SĐT {b1}" : who, e.Content, null, false),
                OrderEventKinds.BuyerNoInvoice => new(e.At, "alert-triangle","Người mua chọn không xuất hóa đơn", e.Recipient is { Length: > 0 } b2 ? $"SĐT {b2}" : who, e.Content, null, false),
                OrderEventKinds.QrIssued => new(e.At, "qrcode", "Tạo mã QR thanh toán", who, e.Content, null, false),
                OrderEventKinds.QrFailed => new(e.At, "alert-triangle", "Tạo mã QR không thành công", who, Join(e.Content, e.Error is null ? null : PartnerText.Scrub(e.Error)), null, true),
                OrderEventKinds.Cancelled => new(e.At, "ban", "Hủy đơn hàng", who, e.Content is { Length: > 0 } why ? $"Lý do: {why}" : null, null, false),
                OrderEventKinds.InvoiceRequested => new(e.At, "file-text", e.Ok ? "Yêu cầu xuất hóa đơn" : "Xuất hóa đơn không thành công", who,
                    Join(e.Content, e.Error is null ? null : PartnerText.Scrub(e.Error)), null, !e.Ok),
                // Operator 2026-12-09: a ZNS (paid template message to the buyer's phone) is named as such, apart from the OA chat.
                OrderEventKinds.ZaloQr when Zns(e) => new(e.At, "send", e.Ok ? "Gửi tin ZNS yêu cầu chuyển khoản qua Zalo" : "Không gửi được tin ZNS yêu cầu chuyển khoản", who, Join(to, e.Error), e.Content, !e.Ok),
                OrderEventKinds.ZaloQr => new(e.At, "send", e.Ok ? "Gửi mã QR qua Zalo OA" : "Không gửi được mã QR qua Zalo OA", who, Join(to, e.Error), e.Content, !e.Ok),
                OrderEventKinds.InvoiceIssued => new(e.At, "file-text", "Xuất hóa đơn điện tử", who, e.Content, null, false),
                OrderEventKinds.InvoiceDraft => new(e.At, "file-text", "Tạo hóa đơn nháp", who, e.Content, null, false),
                // INVOICE-DRAFT-CONFIRM (operator 2026-12-09): the buyer's answer on the draft, and the draft sent to the buyer.
                OrderEventKinds.InvoiceBuyerConfirmed => new(e.At, "circle-check", "Người mua xác nhận hóa đơn nháp chính xác", who, null, null, false),
                OrderEventKinds.InvoiceBuyerExpired => new(e.At, "clock", "Hết hạn chờ người mua xác nhận hóa đơn nháp", who, e.Content, null, false),
                OrderEventKinds.InvoiceBuyerDisputed => new(e.At, "alert-triangle", "Người mua báo hóa đơn nháp chưa đúng", who, e.Content, null, true),
                OrderEventKinds.ZaloInvoiceDraft when Zns(e) => new(e.At, "send", e.Ok ? "Gửi tin ZNS hóa đơn nháp để người mua xác nhận" : "Không gửi được tin ZNS hóa đơn nháp", who, Join(to, e.Error), e.Content, !e.Ok),
                OrderEventKinds.ZaloInvoiceDraft => new(e.At, "send", e.Ok ? "Gửi hóa đơn nháp qua Zalo OA để người mua xác nhận" : "Không gửi được hóa đơn nháp qua Zalo OA", who, Join(to, e.Error), e.Content, !e.Ok),
                OrderEventKinds.InvoiceFailed => new(e.At, "alert-triangle", "Xuất hóa đơn không thành công", who, e.Content is null ? null : PartnerText.Scrub(e.Content), null, true),
                OrderEventKinds.InvoiceEmailed => new(e.At, "mail", "Gửi hóa đơn qua email cho người mua", who, e.Content, null, false),
                OrderEventKinds.ZaloInvoice when Zns(e) => new(e.At, "send", e.Ok ? "Gửi tin ZNS thanh toán thành công và hóa đơn điện tử qua Zalo" : "Không gửi được tin ZNS hóa đơn điện tử", who, Join(to, e.Error), e.Content, !e.Ok),
                OrderEventKinds.ZaloInvoice => new(e.At, "send", e.Ok ? "Gửi hóa đơn qua Zalo OA" : "Không gửi được hóa đơn qua Zalo OA", who, Join(to, e.Error), e.Content, !e.Ok),
                // Operator 2026-12-03: a paid package order activates the package on the buyer's account and sends the sign-in details.
                OrderEventKinds.PackageActivated => new(e.At, "package", e.Ok ? "Kích hoạt gói dịch vụ cho người mua" : "Kích hoạt gói dịch vụ chưa hoàn tất", who, Join(to, e.Error), e.Content, !e.Ok),
                _ => new(e.At, "clock", e.Kind, who, Join(to, e.Content), null, !e.Ok),
            });
        }
        // Zalo chat sends from before the history existed: the time only.
        // A send that failed is in the history already (with why): its claim row is no second entry.
        var logged = data.Events.Where(e => e.Kind is OrderEventKinds.ZaloQr or OrderEventKinds.ZaloInvoice).ToList();
        foreach (var s in data.ChatSends)
        {
            var kind = s.Invoice ? OrderEventKinds.ZaloInvoice : OrderEventKinds.ZaloQr;
            if (logged.Any(e => e.Kind == kind && Math.Abs((e.At - s.At).TotalMinutes) < 2)) continue;
            items.Add(new(s.At, "send", s.Invoice ? "Gửi hóa đơn qua Zalo OA" : "Gửi mã QR qua Zalo OA",
                s.Result == "Người bán gửi" ? "Người bán" : System, "Gửi trước khi có lịch sử chi tiết: nội dung không được lưu.", null, false));
        }
        foreach (var p in activity.Payments)
        {
            // How the money reached this order (operator 2026-12-02): its own QR, the transfer content, or staff reconciliation.
            var how = p.CollectionNo is string no ? $"Qua phiếu thu gộp {no}"
                : p.MatchedBy == "BILL_ID" ? "Quét mã QR riêng của đơn"
                : p.MatchedBy == "CONTENT" ? (o.QrType == TAPortal.Integrations.Tingee.TingeeQrTypes.Static ? "Quét QR tĩnh / chuyển khoản, khớp theo nội dung" : "Chuyển khoản, khớp theo nội dung")
                : p.MatchedBy == "STAFF" ? "Đối soát tay" + (p.ResolvedBy is string staff ? $" bởi {staff}" : "")
                : null;
            var detail = Join(Join(how, p.Bank is { Length: > 0 } bank ? $"Ngân hàng {bank}" : null), Join(p.TransactionCode is { Length: > 0 } code ? $"Mã GD {code}" : null,
                p.Status == "REVIEW" ? "Cần đối soát" : null));
            var content = Join(p.Content is { Length: > 0 } text ? $"Nội dung chuyển khoản: {text}" : null, p.ResolutionNote is { Length: > 0 } note ? $"Ghi chú đối soát: {note}" : null, "\n");
            items.Add(new(p.At, "building-bank", $"Nhận tiền {PaymentText.Money(p.Amount)}", p.MatchedBy == "STAFF" && p.ResolvedBy is string by ? by : "Ngân hàng báo về",
                detail, content, p.Status == "REVIEW"));
        }
        foreach (var p in activity.Manual)
            items.Add(new(p.At, "cash", $"Ghi nhận thanh toán {PaymentText.Money(p.Amount)} ({ManualPaymentMethod.Label(p.Method).ToLowerInvariant()})",
                data.ManualBy.TryGetValue(p.Id, out var by) ? by : "—", p.Note, null, false));
        foreach (var n in activity.BuyerNotices)
            items.Add(new(n.SentAt ?? n.CreatedAt, n.Channel == "SMTP" ? "mail" : "send",
                $"{OrderTimeline.Channel(n.Channel)} báo khách đã nhận tiền" + (n.Status == "FAILED" ? " (lỗi)" : ""), System,
                Join($"Tới {n.Recipient}", OrderTimeline.NoticeStatus(n)), Join(n.Subject, n.Body, "\n"), n.Status == "FAILED"));
        if (o.InvoiceIssuedAt is DateTime issued && !data.Events.Any(e => e.Kind == OrderEventKinds.InvoiceIssued))
            items.Add(new(issued, "file-text", "Xuất hóa đơn điện tử", System, o.InvoiceNumber is string number ? $"Số hóa đơn {number}" : null, null, false));
        if (o.InvoiceEmailedAt is DateTime mailed && !data.Events.Any(e => e.Kind == OrderEventKinds.InvoiceEmailed))
            items.Add(new(mailed, "mail", "Gửi hóa đơn qua email cho người mua", System, null, null, false));
        return items.OrderByDescending(i => i.At).ToList();
    }

    private static bool Zns(OrderEventRow e) => e.Content?.StartsWith("Tin ZNS", StringComparison.Ordinal) == true || e.Error?.Contains("ZNS", StringComparison.Ordinal) == true;

    /// <summary>
    /// Operator 2026-12-07: when the order's current QR last reached the buyer's Zalo (OA chat picture or ZNS), so "Gửi QR qua
    /// Zalo" turns green and reads "Gửi lại"; null when not sent since the QR was made (a new QR has to be sent again).
    /// </summary>
    public static DateTime? ZaloQrSentAt(OrderHistoryData data)
    {
        var qrAt = data.Events.Where(e => e.Kind == OrderEventKinds.QrIssued).Select(e => (DateTime?)e.At).Max() ?? DateTime.MinValue;
        var sends = data.Events.Where(e => e.Kind == OrderEventKinds.ZaloQr && e.Ok).Select(e => e.At)
            .Concat(data.ChatSends.Where(s => !s.Invoice).Select(s => s.At))
            .Where(at => at >= qrAt).ToList();
        return sends.Count == 0 ? null : sends.Max();
    }

    private static string? Join(string? a, string? b, string separator = " · ") =>
        a is { Length: > 0 } && b is { Length: > 0 } ? a + separator + b : a is { Length: > 0 } ? a : b is { Length: > 0 } ? b : null;
}
