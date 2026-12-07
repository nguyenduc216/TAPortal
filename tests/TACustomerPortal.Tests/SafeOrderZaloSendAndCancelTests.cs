using TACustomerPortal.Web.Models;
using TACustomerPortal.Web.Services;
using TAPortal.Integrations;
using Xunit;

namespace TACustomerPortal.Tests;

// Operator 2026-12-07: "Hủy đơn hàng phải nhập lý do"; the QR goes to Zalo only when "Gửi QR qua Zalo" is pressed, and the button
// turns green once sent (pressing it again sends again); the order history keeps a gap below and can be searched.
public sealed class SafeOrderZaloSendAndCancelTests
{
    private static readonly DateTime T0 = new(2026, 12, 7, 13, 0, 0, DateTimeKind.Utc);

    private static OrderEventRow Event(int minutes, string kind, bool ok = true, string? content = null) =>
        new(T0.AddMinutes(minutes), kind, "Người bán", null, null, null, content, ok, ok ? null : "lỗi");

    private static OrderHistoryData Data(params OrderEventRow[] events) => new("Người bán", events, new Dictionary<long, string>(), []);

    [Fact]
    public void TheZaloButtonIsGreenOnlyOnceTheCurrentQrWasSent()
    {
        Assert.Null(OrderHistory.ZaloQrSentAt(Data(Event(1, OrderEventKinds.QrIssued))));                                       // just made: not sent
        Assert.Null(OrderHistory.ZaloQrSentAt(Data(Event(1, OrderEventKinds.QrIssued), Event(2, OrderEventKinds.ZaloQr, ok: false))));   // failed send
        Assert.Equal(T0.AddMinutes(5), OrderHistory.ZaloQrSentAt(Data(Event(1, OrderEventKinds.QrIssued), Event(2, OrderEventKinds.ZaloQr), Event(5, OrderEventKinds.ZaloQr))));
        // A new QR replaces the one sent: it has to be sent again.
        Assert.Null(OrderHistory.ZaloQrSentAt(Data(Event(1, OrderEventKinds.QrIssued), Event(2, OrderEventKinds.ZaloQr), Event(9, OrderEventKinds.QrIssued))));
        // An invoice message is not the QR; a send recorded before the history existed counts.
        Assert.Null(OrderHistory.ZaloQrSentAt(Data(Event(1, OrderEventKinds.QrIssued), Event(3, OrderEventKinds.ZaloInvoice))));
        var old = new OrderHistoryData(null, [], new Dictionary<long, string>(), [new OrderChatSend(T0, false, "Người bán gửi")]);
        Assert.Equal(T0, OrderHistory.ZaloQrSentAt(old));
    }

    [Fact]
    public void TheCancelReasonIsShownInTheHistory()
    {
        var order = new Order(Guid.NewGuid(), "DH261207-0001", null, null, null, null, 1_160_000m, 0m, OrderStatus.Cancelled, null, null, null, null, 60,
            T0.AddDays(7), false, "NONE", null, T0, []);
        var items = OrderHistory.Build(order, new OrderActivity([], []), Data(Event(4, OrderEventKinds.Cancelled, content: "Khách đổi ý")));
        Assert.Equal("Lý do: Khách đổi ý", Assert.Single(items, i => i.Title == "Hủy đơn hàng").Detail);
        var older = OrderHistory.Build(order, new OrderActivity([], []), Data(Event(4, OrderEventKinds.Cancelled)));
        Assert.Null(Assert.Single(older, i => i.Title == "Hủy đơn hàng").Detail);                                            // cancelled before 2026-12-07
    }

    [Fact]
    public void TheOrderPageAsksTheCancelReasonAndShowsTheSentZaloButton()
    {
        string Read(params string[] path) => File.ReadAllText(Path.Combine([Root(), "src", "TACustomerPortal.Web", .. path]));
        var view = Read("Views", "Orders", "Details.cshtml");
        Assert.DoesNotContain("confirm('Hủy đơn", view);                                         // no plain confirm any more
        Assert.Contains("data-cp-show-dialog=\"cancelDialog\"", view);
        Assert.Matches("<textarea[^>]*name=\"reason\"[^>]*required", view);
        Assert.Contains("cp-btn--sent", view);
        Assert.Contains("Đã gửi Zalo · Gửi lại", view);

        var controller = Read("Controllers", "OrdersController.cs");
        Assert.Contains("public async Task<IActionResult> Cancel(Guid id, string? reason)", controller);
        Assert.Contains("\"Nhập lý do hủy đơn.\"", controller);
        Assert.True(controller.IndexOf("Nhập lý do hủy đơn", StringComparison.Ordinal) < controller.IndexOf("payments.CancelAsync(m.CustomerId, await store.MerchantIdAsync(m.CustomerId), order, Actor, reason)", StringComparison.Ordinal));

        var history = Read("Views", "Orders", "_OrderHistory.cshtml");
        Assert.Contains("data-cp-history-search", history);
        Assert.Contains(".cp-history { margin-bottom: 14px; }", Read("wwwroot", "css", "customer.css"));
        Assert.Contains("[data-cp-history-search]", Read("wwwroot", "js", "customer.js"));
    }

    private static string Root()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "TAPortal.sln"))) d = d.Parent;
        return d!.FullName;
    }
}
