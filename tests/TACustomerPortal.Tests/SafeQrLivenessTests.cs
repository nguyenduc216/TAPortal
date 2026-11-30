using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using TACustomerPortal.Web.Models;
using TACustomerPortal.Web.Services;
using TAPortal.Integrations.Tingee;

namespace TACustomerPortal.Tests;

// Operator 2026-11-13: MB dynamic QRs created for 4 days were gone at the bank (1076) within hours while the page still
// showed days left; a dead QR is replaced before it is shown, and a shortened lifetime is reported when the QR is made.
public sealed class SafeQrLivenessTests
{
    [Fact]
    public void ADeadQrIsOnlyOneThePartnerSaysIsGoneOrExpired()
    {
        Assert.True(QrLiveness.IsDead("1076", null));
        Assert.True(QrLiveness.IsDead(null, "Expired"));
        Assert.False(QrLiveness.IsDead(null, "fully-paid"));
        Assert.False(QrLiveness.IsDead(null, null));
        Assert.False(QrLiveness.IsDead("90", null));
    }

    [Fact]
    public void AShortenedLifetimeIsReportedOnlyWhenClearlyBelowTheRequest()
    {
        Assert.Equal(1440, QrLiveness.Shortened(5760, 1440));
        Assert.Null(QrLiveness.Shortened(5760, 5759));
        Assert.Null(QrLiveness.Shortened(1440, null));
        Assert.Null(QrLiveness.Shortened(1440, 0));
        Assert.Equal("1 ngày 0 giờ", QrLiveness.Lifetime(1440));
        Assert.Equal("2 giờ 5 phút", QrLiveness.Lifetime(125));
    }

    [Fact]
    public void TheReplacementKeepsTheExpiryTheCustomerWasGiven()
    {
        var now = new DateTime(2026, 11, 13, 5, 0, 0, DateTimeKind.Utc);
        Assert.Equal(3435, QrLiveness.MinutesLeft(new DateTime(2026, 11, 15, 14, 15, 0, DateTimeKind.Utc), now));
        Assert.Equal(1, QrLiveness.MinutesLeft(now.AddSeconds(10), now));
    }

    [Fact]
    public void TheStatusReadsTheMinutesLeft()
    {
        var status = JsonSerializer.Deserialize<TingeeQrStatus>("""{"billInfo":{"billId":"QRD1","amount":"54000","status":"fully-paid","expireInMinute":1405}}""",
            new JsonSerializerOptions { NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString })!;
        Assert.Equal(1405, status.BillInfo!.ExpireInMinute);
    }
    /// <summary>
    /// Operator 2026-11-30: MB removed dynamic QRs about an hour after creation, and a QR picture sent from the link showed a
    /// code already gone. Pages check at most every 5 minutes; the picture link checks on every opening.
    /// </summary>
    [Fact]
    public async Task ThePictureLinkChecksTheQrEveryTimeWhilePagesWaitFiveMinutes()
    {
        var customer = Guid.NewGuid();
        var store = new SafeCustomerPaymentsTests.MemoryPaymentStore();
        store.Merchants[customer] = 9001;
        var bank = SafeCustomerPaymentsTests.Bank("970422", BankStatus.Active) with { VaAccountNumber = "VQRBASE" };
        store.Banks.Add((customer, bank));
        var order = new Order(Guid.NewGuid(), "DH261130-0001", null, null, bank.Id, null, 2_160_000, 0, OrderStatus.Awaiting, TingeeQrTypes.Recurring,
            "OLDPAYLOAD", "VQROLD", "BILLOLD", 1440, DateTime.UtcNow.AddHours(18), true, OrderInvoiceStatus.None, null, DateTime.UtcNow, []);
        store.Orders.Add((customer, order));
        var tingee = new SafeCustomerPaymentsTests.FakeTingee();
        var payments = new OrderPayments(store, tingee, TimeProvider.System, NullLogger<OrderPayments>.Instance);

        // Alive at the first look.
        Assert.Same(order, await payments.EnsureLiveQrAsync(customer, order, QrLiveness.SystemActor));
        // Gone at the bank a minute later: a page view inside the 5 minutes keeps the old code ...
        tingee.StatusError = new TingeeApiException(QrLiveness.BillMissing, "Bill không tồn tại.");
        Assert.Equal("OLDPAYLOAD", (await payments.EnsureLiveQrAsync(customer, order, QrLiveness.SystemActor)).QrPayload);
        Assert.Empty(tingee.DynamicQrRequests);
        // ... the picture link checks again and draws a new, live code.
        var fresh = await payments.EnsureLiveQrAsync(customer, order, QrLiveness.SystemActor, always: true);
        Assert.Single(tingee.DynamicQrRequests);
        Assert.NotEqual("OLDPAYLOAD", fresh.QrPayload);
        Assert.Equal(fresh.QrPayload, store.Orders.Single().Order.QrPayload);
        Assert.Equal("VQRBASE", tingee.DynamicQrRequests[0].VaAccountNumber);
    }
}
