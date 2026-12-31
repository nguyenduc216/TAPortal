using System.Net;
using TACustomerPortal.Web.Models;
using TACustomerPortal.Web.Services;

namespace TACustomerPortal.Tests;

// Operator 2026-12-31: "Tìm kiếm nâng cao" on the order list (one condition per column, several customers and statuses).
public sealed class SafeOrderSearchTests
{
    private static readonly Guid Lan = Guid.NewGuid(), Minh = Guid.NewGuid();

    private static Order Order(string no, Guid? contact, string? name, string status, decimal amount, decimal paid = 0, string invoice = "NONE", string? invoiceNo = null,
        string? note = null, DateTime? created = null, DateTime? expires = null) =>
        new(Guid.NewGuid(), no, contact, name, null, note, amount, paid, status, null, null, null, null, 1440, expires, true, invoice, null,
            created ?? new DateTime(2026, 12, 30, 3, 0, 0, DateTimeKind.Utc), [], InvoiceNumber: invoiceNo);

    private static readonly Order[] All =
    [
        Order("DH-1", Lan, "Công ty Lan", OrderStatus.Awaiting, 1_000_000, note: "Phí tư vấn Đợt 1", expires: new(2026, 12, 31, 18, 0, 0, DateTimeKind.Utc)),
        Order("DH-2", Minh, "Công ty Minh", OrderStatus.Paid, 5_000_000, 5_000_000, "ISSUED", "16"),
        Order("DH-3", null, null, OrderStatus.Cancelled, 2_000_000, created: new(2026, 12, 30, 18, 0, 0, DateTimeKind.Utc)),
        Order("DH-4", Lan, "Công ty Lan", OrderStatus.Paid, 3_000_000, 3_500_000),
    ];

    private static string Find(OrderSearch s) => string.Join(",", s.Clean().Apply(All).Select(o => o.OrderNo[3..]));

    [Fact]
    public void EachConditionFiltersItsColumnAndAllMustMatch()
    {
        Assert.Equal("1,2,3,4", Find(new()));
        Assert.Equal("1", Find(new() { Q = " tu van dot " }));
        Assert.Equal("1,2,4", Find(new() { Customer = [Lan.ToString().ToUpperInvariant(), Minh.ToString()] }));
        Assert.Equal("3", Find(new() { Customer = [OrderSearch.WalkIn] }));
        Assert.Equal("1,3", Find(new() { Status = [OrderStatus.Awaiting, OrderStatus.Cancelled] }));
        Assert.Equal("4", Find(new() { Status = [OrderSummary.Overpaid] }));
        Assert.Equal("4", Find(new() { Customer = [Lan.ToString()], Status = [OrderStatus.Paid] }));
        Assert.Equal("2", Find(new() { Invoice = ["ISSUED"], InvoiceNo = "16" }));
        Assert.Equal("3,4", Find(new() { AmountFrom = "2.000.000", AmountTo = "3000000" }));
        Assert.Equal("2,4", Find(new() { PaidFrom = "1" }));
    }

    [Fact]
    public void DatesAreVietnamDaysAndReversedRangesAreSwapped()
    {
        Assert.Equal("3", Find(new() { CreatedFrom = new(2026, 12, 31) }));   // 18:00 UTC on the 30th is the 31st in Vietnam
        Assert.Equal("1,2,4", Find(new() { CreatedFrom = new(2026, 12, 30), CreatedTo = new(2026, 12, 1) }));
        Assert.Equal("1", Find(new() { ExpiresFrom = new(2027, 1, 1), ExpiresTo = new(2027, 1, 1) }));
        Assert.Equal("3,4", Find(new() { AmountFrom = "3.000.000", AmountTo = "2.000.000" }));
    }

    [Fact]
    public void UnknownValuesAreDroppedAndOneStatusIsItsCard()
    {
        var s = new OrderSearch { Q = " ", Status = ["", "X"], Customer = ["<b>"], Invoice = ["?"], AmountFrom = "abc" }.Clean();
        Assert.Null(s.Card);
        Assert.Equal(4, s.Apply(All).Count);
        Assert.Equal(OrderStatus.Paid, new OrderSearch { Status = [OrderStatus.Paid] }.Clean().Card);
        Assert.Equal("", new OrderSearch { Status = [OrderStatus.Paid], Q = "a" }.Clean().Card);
    }

    [Fact]
    public async Task ThePageOffersThePopupAndAppliesTheAddress()
    {
        using var f = SafeCustomerPaymentsTests.Factory("OWNER", out var store, out _);
        foreach (var o in All) store.Orders.Add((SafeCustomerPaymentsTests.A, o));
        var c = SafeCustomerPaymentsTests.Client(f);
        var html = WebUtility.HtmlDecode(await c.GetStringAsync("/orders"));
        Assert.Contains("data-cp-show-dialog=\"orderSearchDialog\"", html);
        Assert.Contains("id=\"orderSearchDialog\"", html);
        Assert.DoesNotContain("data-cp-search-summary", html);

        html = WebUtility.HtmlDecode(await c.GetStringAsync($"/orders?customer={Lan}&customer={Minh}&status=PAID&createdFrom=2026-12-01&amountFrom=4.000.000"));
        Assert.Contains("Tìm thấy <strong>1 đơn</strong>", html);
        Assert.Contains("Khách hàng: Công ty Lan, Công ty Minh · Trạng thái: Đã thanh toán · Số tiền: từ 4.000.000 ₫ · Tạo lúc: từ 01/12/2026", html);
        Assert.Contains(">DH-2</a>", html);
        Assert.DoesNotContain(">DH-4</a>", html);

        html = WebUtility.HtmlDecode(await c.GetStringAsync("/orders?q=khongco"));
        Assert.Contains("Không có đơn hàng nào khớp", html);
        html = WebUtility.HtmlDecode(await c.GetStringAsync("/orders?status=CANCELLED"));
        Assert.Matches("aria-current=\"page\"[^>]*data-cp-card=\"CANCELLED\"", html);
        Assert.DoesNotContain("data-cp-search-summary", html);
    }
}
