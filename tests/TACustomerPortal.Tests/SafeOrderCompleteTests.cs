using System.Net;
using TACustomerPortal.Web.Models;
using TACustomerPortal.Web.Services;
using TAPortal.Integrations.Tingee;
using static TACustomerPortal.Tests.SafeCustomerPaymentsTests;

namespace TACustomerPortal.Tests;

// "Hoàn thành đơn hàng" (operator 2026-12-01): the buyer paid outside the QR (cash or another transfer); staff record the
// amount, how it was paid and whether to issue the e-invoice, and the order's states follow the amount against the total.
public sealed class SafeOrderCompleteTests
{
    private static Order OpenOrder(decimal amount, decimal paid = 0, string status = OrderStatus.Awaiting) =>
        new(Guid.NewGuid(), "DH261201-0001", null, null, null, null, amount, paid, status, TingeeQrTypes.Recurring, "QRPAYLOAD", "QRA", "BILL1", 1440,
            DateTime.UtcNow.AddHours(5), true, "NONE", null, DateTime.UtcNow, [OrderMath.Line(1, "Hàng", null, 1, amount, "0")]);

    [Fact]
    public async Task CashForTheWholeOrderCompletesItClosesTheQrAndSkipsTheInvoiceWhenNotTicked()
    {
        using var f = Factory("OWNER", out var store, out var tingee);
        store.Merchants[A] = 9001;
        var order = OpenOrder(2_160_000);
        store.Orders.Add((A, order));
        var c = Client(f);
        var r = await Post(c, $"/orders/complete/{order.Id}", await Token(c, $"/orders/details/{order.Id}"),
            new() { ["Amount"] = "2160000", ["Method"] = ManualPaymentMethod.Cash, ["Note"] = "Thu tại quầy" });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        var saved = store.Orders.Single(o => o.Order.Id == order.Id).Order;
        Assert.Equal((OrderStatus.Paid, 2_160_000m, false, "NONE"), (saved.Status, saved.PaidAmount, saved.AutoIssueInvoice, saved.InvoiceStatus));
        var (_, payment) = Assert.Single(store.ManualPayments);
        Assert.Equal((2_160_000m, ManualPaymentMethod.Cash, "Thu tại quầy", false), (payment.Amount, payment.Method, payment.Note, payment.IssueInvoice));
        Assert.Equal(("QRA", "BILL1"), Assert.Single(tingee.DeletedQrs));
    }

    [Fact]
    public async Task LessThanTheTotalKeepsTheOrderOpenForTheRest()
    {
        using var f = Factory("OWNER", out var store, out var tingee);
        store.Merchants[A] = 9001;
        var order = OpenOrder(2_000_000, 500_000, OrderStatus.Partial);
        store.Orders.Add((A, order));
        var c = Client(f);
        await Post(c, $"/orders/complete/{order.Id}", await Token(c, $"/orders/details/{order.Id}"),
            new() { ["Amount"] = "1000000", ["Method"] = ManualPaymentMethod.Transfer, ["InvoiceMode"] = "DRAFT" });
        var saved = store.Orders.Single(o => o.Order.Id == order.Id).Order;
        Assert.Equal((OrderStatus.Partial, 1_500_000m, 500_000m), (saved.Status, saved.PaidAmount, saved.Remaining));
        Assert.Empty(tingee.DeletedQrs);
    }

    [Theory]
    [InlineData(OrderStatus.Cancelled, "1000", "CASH")]
    [InlineData(OrderStatus.Paid, "1000", "CASH")]
    [InlineData(OrderStatus.Awaiting, "0", "CASH")]
    [InlineData(OrderStatus.Awaiting, "1000.5", "CASH")]
    [InlineData(OrderStatus.Awaiting, "1000", "CARD")]
    public async Task RefusesClosedOrdersAndBadInput(string status, string amount, string method)
    {
        using var f = Factory("OWNER", out var store, out _);
        store.Merchants[A] = 9001;
        var order = OpenOrder(100_000, status == OrderStatus.Paid ? 100_000 : 0, status);
        store.Orders.Add((A, order));
        var c = Client(f);
        await Post(c, $"/orders/complete/{order.Id}", await Token(c, "/orders"), new() { ["Amount"] = amount, ["Method"] = method });
        Assert.Empty(store.ManualPayments);
        Assert.Equal(status, store.Orders.Single().Order.Status);
    }

    [Fact]
    public async Task TheOrderFormChoosesOneOfThreeInvoiceWaysAndKeepsIt()
    {
        using var f = Factory("OWNER", out var store, out _);
        store.Merchants[A] = 9001;
        var account = Bank("970418", BankStatus.Active, TingeeAccountTypes.Business) with { VaAccountNumber = "TINGEE8888" };
        store.Banks.Add((A, account));
        var bank = account.Id;
        var c = Client(f);
        var form = WebUtility.HtmlDecode(await c.GetStringAsync("/orders/create"));
        Assert.Contains("name=\"InvoiceMode\" value=\"SIGNED\" checked=\"checked\"", form);   // payment settings: issue automatically
        Assert.Contains("Xuất hóa đơn nháp", form);
        Assert.DoesNotContain("name=\"AutoIssueInvoice\"", form);
        foreach (var (mode, auto, kept) in new[] { ("DRAFT", true, "DRAFT"), ("NONE", false, null), ("SIGNED", true, "SIGNED") })
        {
            var r = await Post(c, "/orders/create", await Token(c, "/orders/create"), new()
            {
                ["BankAccountId"] = bank.ToString(), ["QrExpireMinutes"] = "60", ["InvoiceMode"] = mode,
                ["Lines[0].ItemName"] = "Phí dịch vụ", ["Lines[0].Quantity"] = "1", ["Lines[0].UnitPrice"] = "100000", ["Lines[0].TaxRate"] = "0",
            });
            Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
            var saved = store.Orders.Last().Order;
            Assert.Equal((auto, kept), (saved.AutoIssueInvoice, saved.InvoiceIssueMode));
        }
        var draft = store.Orders.Single(o => o.Order.InvoiceIssueMode == "DRAFT").Order;
        var details = WebUtility.HtmlDecode(await c.GetStringAsync($"/orders/details/{draft.Id}"));
        Assert.Contains("Tự động xuất hóa đơn nháp khi thanh toán đủ", details);
        Assert.Contains("Xuất hóa đơn nháp", await c.GetStringAsync($"/orders/edit/{draft.Id}"));
    }

    [Fact]
    public async Task ViewersCannotCompleteOrders()
    {
        using var f = Factory("VIEWER", out var store, out _);
        var order = OpenOrder(100_000);
        store.Orders.Add((A, order));
        var c = Client(f);
        var r = await Post(c, $"/orders/complete/{order.Id}", await Token(c, "/orders"), new() { ["Amount"] = "100000", ["Method"] = "CASH" });
        Assert.NotEqual(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Empty(store.ManualPayments);
    }

    [Fact]
    public async Task DetailsOfferTheDialogOnlyWhileTheOrderCanTakeMoney()
    {
        using var f = Factory("OWNER", out var store, out _);
        var open = OpenOrder(2_160_000);
        var paid = OpenOrder(100_000, 100_000, OrderStatus.Paid) with { QrPayload = null };
        store.Orders.Add((A, open));
        store.Orders.Add((A, paid));
        var c = Client(f);
        var html = WebUtility.HtmlDecode(await c.GetStringAsync($"/orders/details/{open.Id}"));
        Assert.Contains("data-cp-show-dialog=\"completeDialog\"", html);
        Assert.Contains("Hoàn thành đơn", html);
        Assert.Contains("name=\"Amount\"", html);
        Assert.Contains("value=\"2160000\"", html);
        Assert.Contains("value=\"2.160.000\" data-cp-price-view data-cp-complete-amount", html);
        Assert.Contains("value=\"CASH\" checked", html);
        Assert.Contains("value=\"TRANSFER\"", html);
        // Hóa đơn: one of three (operator 2026-12-01); invoicing is not set up here, so only "Không xuất" is open and chosen.
        Assert.Contains("name=\"InvoiceMode\" value=\"SIGNED\" disabled=\"disabled\"", html);
        Assert.Contains("name=\"InvoiceMode\" value=\"DRAFT\" disabled=\"disabled\"", html);
        Assert.Contains("name=\"InvoiceMode\" value=\"NONE\" checked=\"checked\"", html);
        Assert.Contains("Xuất hóa đơn nháp", html);
        Assert.DoesNotContain("name=\"IssueInvoice\"", html);
        Assert.DoesNotContain("completeDialog", WebUtility.HtmlDecode(await c.GetStringAsync($"/orders/details/{paid.Id}")));
    }

    [Fact]
    public void TimelineShowsAHandRecordedPaymentAsPaidMatchedAndKnownToTheBuyer()
    {
        var order = OpenOrder(2_160_000, 2_160_000, OrderStatus.Paid) with { AutoIssueInvoice = false, ManualPaidAmount = 2_160_000 };
        var activity = new OrderActivity([], [], [new OrderManualPayment(1, 2_160_000, ManualPaymentMethod.Cash, DateTime.UtcNow, "Thu tại quầy")]);
        var steps = OrderTimeline.Build(order, OrderStatus.Paid, activity, null, true, false).ToDictionary(s => s.Key);
        Assert.Equal(TimelineState.Done, steps["paid"].State);
        Assert.Contains("Tiền mặt (ghi nhận tay) · Thu tại quầy", Assert.Single(steps["paid"].Lines));
        Assert.Equal(TimelineState.Done, steps["matched"].State);
        Assert.Equal((TimelineState.Done, "Khách đã thanh toán trực tiếp"), (steps["notified"].State, steps["notified"].Summary));
        Assert.Equal(TimelineState.Skipped, steps["invoice"].State);
    }

    [Fact]
    public void HandRecordedMoneyIsNotALossAgainstThePaymentService()
    {
        var order = OpenOrder(2_000_000, 2_000_000, OrderStatus.Paid) with { PartnerPaidAmount = 500_000, ManualPaidAmount = 1_500_000 };
        Assert.False(order.PartnerDiffers);
        Assert.True((order with { ManualPaidAmount = 0 }).PartnerDiffers);
    }

    [Fact]
    public void MigrationCreatesTheTableWithItsChecksAndScripts()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "TAPortal.sln"))) root = Path.GetDirectoryName(root)!;
        var migration = File.ReadAllText(Path.Combine(root, "database", "migrations", "080-order-manual-payments.sql"));
        Assert.Contains("CREATE TABLE dbo.CustomerOrderManualPayments", migration);
        Assert.Contains("CHECK (Method IN ('CASH','TRANSFER'))", migration);
        Assert.Contains("CHECK (Amount > 0)", migration);
        Assert.Contains("VERIFY_STATUS=", File.ReadAllText(Path.Combine(root, "database", "scripts", "147-verify-order-manual-payments.sql")));
        Assert.Contains("DROP TABLE dbo.CustomerOrderManualPayments", File.ReadAllText(Path.Combine(root, "database", "scripts", "148-rollback-order-manual-payments.sql")));
    }
}
