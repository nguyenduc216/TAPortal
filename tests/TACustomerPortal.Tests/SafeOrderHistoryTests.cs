using TACustomerPortal.Web.Models;
using TACustomerPortal.Web.Services;
using TAPortal.Integrations;
using Xunit;

namespace TACustomerPortal.Tests;

// Operator 2026-12-02: each order shows its history (folded): who created it and when, QR, payments, messages to the buyer
// with the text sent, e-invoice, cancellation; newest first.
public sealed class SafeOrderHistoryTests
{
    private static readonly DateTime T0 = new(2026, 12, 2, 2, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void TheHistoryNamesWhoDidWhatAndKeepsTheTextSentToTheBuyer()
    {
        var order = new Order(Guid.NewGuid(), "DH261202-0002", null, "Anh Đức", null, null, 2_160_000m, 2_160_000m, OrderStatus.Paid, null, null, null, null, 60,
            T0.AddHours(1), true, "ISSUED", null, T0, [], InvoiceNumber: "00000125", InvoiceIssuedAt: T0.AddMinutes(30));
        var activity = new OrderActivity([new OrderPayment(7, 2_160_000m, T0.AddMinutes(20), "MATCHED", null)],
            [new OrderNotice(7, "SMTP", "khach@example.vn", "SENT", T0.AddMinutes(21), T0.AddMinutes(21), "Đã nhận thanh toán", "Kính gửi Anh Đức…", null)]);
        var data = new OrderHistoryData("Nguyễn Văn A",
        [
            new(T0.AddMinutes(1), OrderEventKinds.QrIssued, "Nguyễn Văn A", null, null, null, "Số tiền 2.160.000 ₫", true, null),
            new(T0.AddMinutes(2), OrderEventKinds.ZaloQr, null, "Tự động gửi khi tạo QR", "ZALO_OA", "0912345678", "Mã QR thanh toán đơn hàng DH261202-0002…", true, null),
            new(T0.AddMinutes(3), OrderEventKinds.ZaloQr, "Nguyễn Văn A", null, "ZALO_OA", "0912345678", null, false, "Khách chưa nhắn OA trong 7 ngày"),
            new(T0.AddMinutes(31), OrderEventKinds.ZaloInvoice, null, "Tự động gửi khi xuất hóa đơn", "ZALO_OA", "0912345678", "Hóa đơn điện tử đơn hàng…", true, null),
        ], new Dictionary<long, string>(), [new OrderChatSend(T0.AddMinutes(2), false, "Đang gửi")]);

        var items = OrderHistory.Build(order, activity, data);

        Assert.Equal(items.OrderByDescending(i => i.At).Select(i => i.Title), items.Select(i => i.Title));   // newest first
        var created = Assert.Single(items, i => i.Title == "Tạo đơn hàng");
        Assert.Equal(("Nguyễn Văn A", T0), (created.Who, created.At));
        var qr = Assert.Single(items, i => i.Title == "Gửi mã QR qua Zalo OA");             // the old send record is not shown twice
        Assert.Equal(("Tự động gửi khi tạo QR", "Tới 0912345678"), (qr.Who, qr.Detail));
        Assert.StartsWith("Mã QR thanh toán đơn hàng", qr.Content);
        var failed = Assert.Single(items, i => i.Title == "Không gửi được mã QR qua Zalo OA");
        Assert.True(failed.Failed);
        Assert.Contains("Khách chưa nhắn OA trong 7 ngày", failed.Detail);
        Assert.Contains(items, i => i.Title == "Gửi hóa đơn qua Zalo OA" && i.Content!.StartsWith("Hóa đơn điện tử"));
        Assert.Contains(items, i => i.Title == "Nhận chuyển khoản 2.160.000 ₫");
        Assert.Contains(items, i => i.Title.StartsWith("Email báo khách đã nhận tiền") && i.Content!.Contains("Kính gửi Anh Đức"));
        Assert.Contains(items, i => i.Title == "Xuất hóa đơn điện tử" && i.Detail == "Số hóa đơn 00000125");
    }

    [Fact]
    public void AZaloSendFromBeforeTheHistoryShowsItsTimeOnly()
    {
        var order = new Order(Guid.NewGuid(), "DH261106-0001", null, null, null, null, 100_000m, 0, OrderStatus.Awaiting, null, null, null, null, 60,
            T0.AddHours(1), false, "NONE", null, T0, []);
        var items = OrderHistory.Build(order, OrderActivity.Empty, new OrderHistoryData(null, [], new Dictionary<long, string>(), [new OrderChatSend(T0.AddMinutes(5), false, "Người bán gửi")]));
        var sent = Assert.Single(items, i => i.Title == "Gửi mã QR qua Zalo OA");
        Assert.Equal("Người bán", sent.Who);
        Assert.Null(sent.Content);
        Assert.Contains("nội dung không được lưu", sent.Detail);
        Assert.Equal("—", Assert.Single(items, i => i.Title == "Tạo đơn hàng").Who);
    }
}
