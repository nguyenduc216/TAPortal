using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using TACustomerPortal.Web.Services;
using TAPortal.Integrations;
using TAPortal.Integrations.Notifications;
using TAPortal.Integrations.Tingee;
using static TACustomerPortal.Tests.SafeCustomerEInvoiceTests;
using static TACustomerPortal.Tests.SafeCustomerPaymentsTests;
using static TACustomerPortal.Tests.SafeEasyInvoiceTests;

namespace TACustomerPortal.Tests;

// INVOICE-DRAFT-CONFIRM (operator 2026-12-09): a draft e-invoice made on purpose is shown to the buyer on the payment page with
// the same "Xem hóa đơn" link; the buyer confirms it (asked again) and it is signed, or says what is wrong. No SQL: the memory
// stores follow SqlOrderInvoiceStore's rules.
public sealed class SafeInvoiceDraftConfirmTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ADraftMadeOnPurposeWaitsForTheBuyerAndIsSignedOnceConfirmed()
    {
        var (store, api, invoicer, customer, order) = Setup();
        Assert.Equal(OrderInvoiceStatus.Draft, (await invoicer.IssueAsync(customer, order, manual: false)).Status);
        Assert.Equal(InvoiceBuyerChecks.Waiting, store.Order(order).InvoiceBuyerCheck);
        Assert.Equal([order], store.DraftAnnouncementsForgotten);   // a new draft is announced (again)
        var key = Assert.Single(api.Drafts).Ikey;

        var confirmed = await invoicer.BuyerConfirmAsync(customer, order);
        Assert.NotNull(confirmed);
        Assert.True(confirmed.Issued);
        Assert.Equal((OrderInvoiceStatus.Issued, InvoiceBuyerChecks.Confirmed), (store.Order(order).InvoiceStatus, store.Order(order).InvoiceBuyerCheck));
        Assert.Equal([key], api.Issued.Select(c => c.Ikey));   // the draft itself is signed: same key, no second invoice

        Assert.Null(await invoicer.BuyerConfirmAsync(customer, order));   // nothing waits any more
        Assert.Single(api.Issued);
    }

    [Fact]
    public async Task AConfirmedDraftThatCannotBeSignedStaysForTheSeller()
    {
        var (store, api, invoicer, customer, order) = Setup();
        await invoicer.IssueAsync(customer, order, manual: false);
        api.IssueErrors.Enqueue(new TAPortal.Integrations.SoftDreams.EasyInvoiceApiException("4", "E301", "Chứng thư số không hợp lệ"));
        var outcome = await invoicer.BuyerConfirmAsync(customer, order);
        Assert.NotNull(outcome);
        Assert.Equal(OrderInvoiceStatus.Draft, outcome.Status);
        var o = store.Order(order);
        Assert.Equal((OrderInvoiceStatus.Draft, InvoiceBuyerChecks.Confirmed), (o.InvoiceStatus, o.InvoiceBuyerCheck));
        Assert.Equal([], store.DraftAnnouncementsForgotten.Skip(1));   // signing it again never resets the buyer's answer
        Assert.Null(await invoicer.BuyerConfirmAsync(customer, order));   // already confirmed: the seller signs it now

        // The seller's "Ký và xuất hóa đơn từ bản nháp" later signs it.
        Assert.True((await invoicer.IssueAsync(customer, order, manual: true, mode: InvoiceIssueModes.Signed)).Issued);
        Assert.Equal(InvoiceBuyerChecks.Confirmed, store.Order(order).InvoiceBuyerCheck);
    }

    [Fact]
    public async Task TheBuyerSaysWhatIsWrongAndMayStillConfirmUntilTheDraftIsRemoved()
    {
        var (store, _, invoicer, customer, order) = Setup();
        await invoicer.IssueAsync(customer, order, manual: false);
        Assert.True(await store.BuyerCheckAsync(customer, order, confirmed: false, "Sai mã số thuế"));
        Assert.Equal((InvoiceBuyerChecks.Disputed, "Sai mã số thuế"), (store.Order(order).InvoiceBuyerCheck, store.Order(order).InvoiceBuyerNote));
        Assert.False(await store.BuyerCheckAsync(Guid.NewGuid(), order, confirmed: true, null));   // another company never answers it

        // The seller removes the draft: nothing waits for the buyer any more.
        var code = store.Order(order).InvoiceCode!;
        Assert.Equal(OrderInvoiceStatus.None, (await invoicer.RemoveDraftAsync(customer, order, "DH261209-0001", code)).Status);
        Assert.Null(store.Order(order).InvoiceBuyerCheck);
        Assert.Null(await invoicer.BuyerConfirmAsync(customer, order));
    }

    // SELLER-CONSENT-OTP (operator 2026-12-14): a draft the buyer leaves unanswered is signed after the deadline so the invoice
    // is not made late; a draft the buyer said is wrong waits for the seller.
    [Fact]
    public async Task ADraftUnansweredPastTheDeadlineIsSignedButNotOneTheBuyerDisputed()
    {
        var (store, api, invoicer, customer, order) = Setup();
        await invoicer.IssueAsync(customer, order, manual: false);
        store.Update(order, o => o with { InvoiceBuyerCheckAt = Now.UtcDateTime - InvoiceBuyerChecks.Deadline + TimeSpan.FromMinutes(1) });
        Assert.Equal(0, await invoicer.RunOnceAsync());                   // not yet
        Assert.Equal(InvoiceBuyerChecks.Waiting, store.Order(order).InvoiceBuyerCheck);

        store.Update(order, o => o with { InvoiceBuyerCheckAt = Now.UtcDateTime - InvoiceBuyerChecks.Deadline - TimeSpan.FromMinutes(1) });
        Assert.Equal(1, await invoicer.RunOnceAsync());
        Assert.Equal((OrderInvoiceStatus.Issued, InvoiceBuyerChecks.Expired), (store.Order(order).InvoiceStatus, store.Order(order).InvoiceBuyerCheck));
        Assert.Equal([api.Drafts[0].Ikey], api.Issued.Select(i => i.Ikey));   // the draft itself is signed
        Assert.Equal(0, await invoicer.RunOnceAsync());

        var (store2, api2, invoicer2, customer2, order2) = Setup();
        await invoicer2.IssueAsync(customer2, order2, manual: false);
        await store2.BuyerCheckAsync(customer2, order2, confirmed: false, "Sai tên");
        store2.Update(order2, o => o with { InvoiceBuyerCheckAt = Now.UtcDateTime.AddDays(-10) });
        Assert.Equal(0, await invoicer2.RunOnceAsync());
        Assert.Equal((OrderInvoiceStatus.Draft, InvoiceBuyerChecks.Disputed), (store2.Order(order2).InvoiceStatus, store2.Order(order2).InvoiceBuyerCheck));
        Assert.Empty(api2.Issued);
        Assert.Contains("Sau 2 ngày chưa xác nhận", PayInvoiceView.DraftHint(OrderAt(OrderInvoiceStatus.Draft, InvoiceBuyerChecks.Waiting)));
        Assert.False(PayInvoiceView.AwaitsBuyer(OrderAt(OrderInvoiceStatus.Draft, InvoiceBuyerChecks.Expired)));
    }

    [Fact]
    public void OnlyIssuedInvoicesAndDraftsForTheBuyerAreShownOnThePaymentPage()
    {
        var o = OrderAt(OrderInvoiceStatus.Draft, null);
        Assert.False(PayInvoiceView.ShowsPdf(o));                 // a draft left because signing failed stays with the seller
        Assert.False(PayInvoiceView.AwaitsBuyer(o));
        Assert.True(PayInvoiceView.ShowsPdf(OrderAt(OrderInvoiceStatus.Issued, null)));
        Assert.True(PayInvoiceView.AwaitsBuyer(OrderAt(OrderInvoiceStatus.Draft, InvoiceBuyerChecks.Waiting)));
        Assert.True(PayInvoiceView.AwaitsBuyer(OrderAt(OrderInvoiceStatus.Draft, InvoiceBuyerChecks.Disputed)));
        Assert.False(PayInvoiceView.AwaitsBuyer(OrderAt(OrderInvoiceStatus.Draft, InvoiceBuyerChecks.Confirmed)));
        Assert.True(PayInvoiceView.ShowsDraft(OrderAt(OrderInvoiceStatus.Draft, InvoiceBuyerChecks.Confirmed)));
        Assert.False(PayInvoiceView.AwaitsBuyer(OrderAt(OrderInvoiceStatus.Issued, InvoiceBuyerChecks.Confirmed)));
    }

    [Fact]
    public void TheDraftGoesToZaloWithTheSameTemplateAndLink()
    {
        var i = new ZaloOaInvoice(Guid.NewGuid(), Guid.NewGuid(), "DH261209-0001", "Công ty Bình Minh", "tok", "0901234567", null, null, Now.UtcDateTime, 1_080_000, "Anh Nam");
        var data = InvoiceIssuedZns.DraftData(i);
        Assert.Equal(InvoiceIssuedZns.Data(i).Keys.Order(), data.Keys.Order());   // the approved template's parameters, nothing more
        Assert.Equal(("Bản nháp - chờ xác nhận", "Bấm nút bên dưới để xác nhận"), (data["invoice_no"], data["lookup_code"]));
        Assert.All(data.Values, v => Assert.True(v.Length <= 100));
        Assert.True(data["invoice_no"].Length <= 30 && data["lookup_code"].Length <= 30);
        var text = ZaloOaChatText.DraftCaption(i, reminder: false);
        Assert.Contains("Hóa đơn nháp đơn hàng DH261209-0001", text);
        Assert.Contains("Xác nhận hóa đơn chính xác", text);
        Assert.StartsWith("Nhắc lại: ", ZaloOaChatText.DraftCaption(i, reminder: true));
        Assert.Equal(TimeSpan.FromDays(1), ZaloOaChat.DraftReminderAfter);
    }

    [Fact]
    public async Task TheBuyerSeesTheDraftConfirmsItAndGetsTheSignedInvoice()
    {
        var invoices = new MemoryInvoiceStore();
        var easy = new FakeEasyInvoice();
        using var f = Factory("MEMBER", out var payments, out _, invoiceStore: invoices, easyInvoice: easy);
        invoices.Payments = payments;
        invoices.Settings[A] = Connected(A) with { IssueMode = InvoiceIssueModes.Draft };
        var order = OrderAt(OrderInvoiceStatus.Draft, InvoiceBuyerChecks.Waiting);
        payments.Orders.Add((A, order));
        var pages = f.Services.GetRequiredService<MemoryOrderPageStore>();
        var token = await pages.TokenAsync(A, order.Id);
        var c = Client(f);

        var page = WebUtility.HtmlDecode(await c.GetStringAsync($"/pay/{token}"));
        Assert.Contains("HÓA ĐƠN NHÁP", page);
        Assert.Contains("cp-pay__inv-pages--draft", page);
        Assert.Contains("Xác nhận hóa đơn chính xác", page);
        Assert.Contains("data-cp-inv-confirm", page);                     // asked again in a box before signing
        Assert.Contains("Thông tin chưa đúng", page);
        Assert.DoesNotContain("Tải hóa đơn PDF", page);                    // a draft is not downloaded as an invoice
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/pay/{token}/invoice.pdf")).StatusCode);

        var form = await Token(c, $"/pay/{token}");
        Assert.Equal(HttpStatusCode.Redirect, (await Post(c, $"/pay/{token}/invoice/wrong", form, new() { ["note"] = " " })).StatusCode);
        Assert.Equal(InvoiceBuyerChecks.Waiting, invoices.Order(order.Id).InvoiceBuyerCheck);   // an empty note is not sent
        var wrong = await Post(c, $"/pay/{token}/invoice/wrong", form, new() { ["note"] = "Sai địa chỉ" });
        Assert.Equal(HttpStatusCode.Redirect, wrong.StatusCode);
        Assert.Equal((InvoiceBuyerChecks.Disputed, "Sai địa chỉ"), (invoices.Order(order.Id).InvoiceBuyerCheck, invoices.Order(order.Id).InvoiceBuyerNote));
        Assert.Contains("“Sai địa chỉ”", WebUtility.HtmlDecode(await c.GetStringAsync($"/pay/{token}")));

        var ok = await Post(c, $"/pay/{token}/invoice/confirm", form, []);
        Assert.Equal(HttpStatusCode.Redirect, ok.StatusCode);
        Assert.EndsWith("#invoice", ok.Headers.Location!.ToString());
        Assert.Equal((OrderInvoiceStatus.Issued, InvoiceBuyerChecks.Confirmed), (invoices.Order(order.Id).InvoiceStatus, invoices.Order(order.Id).InvoiceBuyerCheck));
        Assert.Equal([order.InvoiceCode], easy.Issued.Select(i => i.Ikey));
        var after = WebUtility.HtmlDecode(await c.GetStringAsync($"/pay/{token}"));
        Assert.Contains("đã được ký và phát hành", after);
        Assert.DoesNotContain("HÓA ĐƠN NHÁP", after);
        Assert.Contains("Tải hóa đơn PDF", after);

        // Without the site's form token nothing is confirmed.
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsync($"/pay/{token}/invoice/confirm", new FormUrlEncodedContent([]))).StatusCode);
    }

    [Fact]
    public async Task ADraftLeftBecauseSigningFailedStaysHiddenFromTheBuyer()
    {
        using var f = Factory("MEMBER", out var payments, out _);
        var order = OrderAt(OrderInvoiceStatus.Draft, null);
        payments.Orders.Add((A, order));
        var token = await f.Services.GetRequiredService<MemoryOrderPageStore>().TokenAsync(A, order.Id);
        var c = Client(f);
        var page = WebUtility.HtmlDecode(await c.GetStringAsync($"/pay/{token}"));
        Assert.DoesNotContain("HÓA ĐƠN NHÁP", page);
        Assert.DoesNotContain("Xác nhận hóa đơn chính xác", page);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/pay/{token}/invoice.pdf")).StatusCode);
        var form = await Token(c, $"/pay/{token}");
        await Post(c, $"/pay/{token}/invoice/confirm", form, []);
        Assert.Null(payments.Orders.Single(o => o.Order.Id == order.Id).Order.InvoiceBuyerCheck);
    }

    // Operator 2026-12-29: "Xuất hóa đơn nháp" on an order not paid yet, and its link for the buyer.
    private static TACustomerPortal.Web.Services.Order Unpaid() => OrderAt(OrderInvoiceStatus.None, null) with
        { Status = OrderStatus.Awaiting, PaidAmount = 0, InvoiceCode = null, InvoiceIssueMode = InvoiceIssueModes.Signed };

    [Fact]
    public async Task APreviewDraftOfAnUnpaidOrderIsNeverSignedUntilThePaymentThenTheOrderIssuesAsUsual()
    {
        var (store, api, invoicer, customer, order) = Setup();
        store.Update(order, _ => Unpaid() with { Id = order });
        Assert.Equal(OrderInvoiceStatus.Draft, (await invoicer.PreviewDraftAsync(customer, order)).Status);
        Assert.Equal((OrderInvoiceStatus.Draft, InvoiceBuyerChecks.Preview), (store.Order(order).InvoiceStatus, store.Order(order).InvoiceBuyerCheck));
        store.Update(order, o => o with { InvoiceBuyerCheckAt = Now.UtcDateTime.AddDays(-30) });
        Assert.Equal(0, await invoicer.RunOnceAsync());                      // no deadline runs on a preview
        Assert.Null(await invoicer.BuyerConfirmAsync(customer, order));
        Assert.Equal(OrderInvoiceStatus.Draft, (await invoicer.PreviewDraftAsync(customer, order)).Status);   // again: the same draft
        Assert.Single(api.Drafts.Select(d => d.Ikey).Distinct());
        Assert.Empty(api.Issued);

        store.Update(order, o => o with { Status = OrderStatus.Paid, PaidAmount = o.Amount });
        Assert.Equal(OrderInvoiceStatus.None, (await invoicer.PreviewDraftAsync(customer, order)).Status);    // now the worker's
        Assert.Equal(1, await invoicer.RunOnceAsync());
        Assert.Equal((OrderInvoiceStatus.Issued, null), (store.Order(order).InvoiceStatus, store.Order(order).InvoiceBuyerCheck));
        Assert.Equal([api.Drafts[0].Ikey], api.Issued.Select(i => i.Ikey));   // the draft became the invoice, not a second one
    }

    [Fact]
    public async Task APaidPreviewFollowsTheOrdersOwnChoice()
    {
        // Draft choice: the paid order's draft waits for the buyer as before.
        var (store, api, invoicer, customer, order) = Setup();
        store.Update(order, _ => Unpaid() with { Id = order, InvoiceIssueMode = InvoiceIssueModes.Draft });
        await invoicer.PreviewDraftAsync(customer, order);
        store.Update(order, o => o with { Status = OrderStatus.Paid, PaidAmount = o.Amount });
        await invoicer.RunOnceAsync();
        Assert.Equal((OrderInvoiceStatus.Draft, InvoiceBuyerChecks.Waiting), (store.Order(order).InvoiceStatus, store.Order(order).InvoiceBuyerCheck));
        Assert.Empty(api.Issued);

        // No automatic invoice: the preview stays a preview.
        var (store2, api2, invoicer2, customer2, order2) = Setup();
        store2.Update(order2, _ => Unpaid() with { Id = order2, AutoIssueInvoice = false, InvoiceIssueMode = null });
        await invoicer2.PreviewDraftAsync(customer2, order2);
        store2.Update(order2, o => o with { Status = OrderStatus.Paid, PaidAmount = o.Amount });
        Assert.Equal(0, await invoicer2.RunOnceAsync());
        Assert.Equal(InvoiceBuyerChecks.Preview, store2.Order(order2).InvoiceBuyerCheck);
        Assert.Empty(api2.Issued);

        // A failed automatic signing is retried like any order's, not left as a draft.
        var (store3, api3, invoicer3, customer3, order3) = Setup();
        store3.Update(order3, _ => Unpaid() with { Id = order3 });
        await invoicer3.PreviewDraftAsync(customer3, order3);
        store3.Update(order3, o => o with { Status = OrderStatus.Paid, PaidAmount = o.Amount });
        api3.IssueErrors.Enqueue(new HttpRequestException("down"));
        await invoicer3.RunOnceAsync();
        Assert.Equal(OrderInvoiceStatus.Pending, store3.Order(order3).InvoiceStatus);
        Assert.True(store3.NextAttempt.ContainsKey(order3));
    }

    [Fact]
    public async Task RemovingAPreviewKeepsHowTheOrderIsInvoicedAndACancelledOrderHidesIt()
    {
        var (store, _, invoicer, customer, order) = Setup();
        store.Update(order, _ => Unpaid() with { Id = order });
        await invoicer.PreviewDraftAsync(customer, order);
        var o = store.Order(order);
        Assert.False(PayInvoiceView.ShowsDraft(o with { Status = OrderStatus.Cancelled }));
        await invoicer.RemoveDraftAsync(customer, order, o.OrderNo, o.InvoiceCode!, preview: true);
        o = store.Order(order);
        Assert.Equal((OrderInvoiceStatus.None, true, InvoiceIssueModes.Signed, null), (o.InvoiceStatus, o.AutoIssueInvoice, o.InvoiceIssueMode, o.InvoiceBuyerCheck));
    }

    [Fact]
    public async Task TheSellerMakesTheDraftCopiesItsLinkAndTheBuyerOpensItWithoutLoggingIn()
    {
        var invoices = new MemoryInvoiceStore();
        var easy = new FakeEasyInvoice();
        using var f = Factory("OWNER", out var payments, out _, invoiceStore: invoices, easyInvoice: easy);
        invoices.Payments = payments;
        payments.Merchants[A] = 9001;
        invoices.Settings[A] = Connected(A);
        var order = Unpaid();
        payments.Orders.Add((A, order));
        var c = Client(f);
        var url = $"/orders/details/{order.Id}";
        var before = WebUtility.HtmlDecode(await c.GetStringAsync(url));
        Assert.Contains("<span>Xuất hóa đơn nháp</span>", before);
        Assert.Contains("target=\"_blank\"", before);

        var r = await Post(c, $"/orders/previewinvoicedraft/{order.Id}", await Token(c, url), new());
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Single(easy.Drafts);
        Assert.Empty(easy.Issued);
        var after = WebUtility.HtmlDecode(await c.GetStringAsync(url));
        var token = await f.Services.GetRequiredService<MemoryOrderPageStore>().TokenAsync(A, order.Id);
        Assert.EndsWith($"/pay/{token}/invoice", r.Headers.Location!.ToString());   // straight to the draft's page
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(after, "data-cp-preview-draft>"));
        Assert.DoesNotContain("<span>Xem bản nháp PDF</span>", after);      // one button only
        Assert.DoesNotContain("data-cp-draft-link", after);
        Assert.DoesNotContain("Ký số và phát hành", after);                 // not paid: nothing to sign here

        using var anonymous = f.CreateClient(new() { AllowAutoRedirect = false });
        var page = WebUtility.HtmlDecode(await anonymous.GetStringAsync($"/pay/{token}/invoice"));
        Assert.Contains("HÓA ĐƠN NHÁP", page);
        Assert.Contains($"data-src=\"/pay/{token}/invoice.pdf\"", page);
        Assert.Contains("Tải hóa đơn nháp PDF", page);
        Assert.Contains($"/pay/{token}/invoice\" data-cp-draft-link", page);
        // Operator 2026-12-29: only the invoice; the transfer is asked for by the QR on Zalo.
        foreach (var payment in new[] { "huyển khoản", "QR", "card.png", "data-cp-poll", "bankApps", "Số tài khoản", "Xác nhận hóa đơn chính xác", "data-cp-tax-input" })
            Assert.DoesNotContain(payment, page);

        var payPage = WebUtility.HtmlDecode(await anonymous.GetStringAsync($"/pay/{token}"));   // the payment page keeps its own things
        Assert.Contains("aria-label=\"Mã QR thanh toán\"", payPage);
        Assert.Contains("data-cp-tax-input", payPage);
        Assert.Contains("để quý khách xem trước", payPage);
        Assert.DoesNotContain("data-cp-draft-link", payPage);
        Assert.Equal("application/pdf", (await anonymous.GetAsync($"/pay/{token}/invoice.pdf")).Content.Headers.ContentType!.MediaType);
    }

    // ---- helpers ---------------------------------------------------------------------------------------
    private static TACustomerPortal.Web.Services.Order OrderAt(string invoiceStatus, string? check) =>
        new(Guid.NewGuid(), "DH261209-0001", null, null, null, "Dịch vụ kế toán", 1_080_000, 1_080_000, OrderStatus.Paid, null, null, null, null, 1440, null, true,
            invoiceStatus, null, Now.UtcDateTime.AddHours(-1), [OrderMath.Line(1, "Dịch vụ kế toán tháng 12", "Tháng", 1, 1_000_000, "8")],
            InvoiceCode: "DH2612090001-ABCDEF12", InvoiceIssueMode: InvoiceIssueModes.Draft, InvoiceBuyerCheck: check);

    private static (MemoryInvoiceStore Store, FakeEasyInvoice Api, OrderInvoicer Invoicer, Guid Customer, Guid Order) Setup()
    {
        var payments = new MemoryPaymentStore();
        var customer = Guid.NewGuid();
        var order = OrderAt(OrderInvoiceStatus.Pending, null) with { InvoiceCode = null };
        payments.Orders.Add((customer, order));
        var store = new MemoryInvoiceStore { Payments = payments, PaidAt = { [order.Id] = Now.UtcDateTime } };
        store.Settings[customer] = Connected(customer) with { IssueMode = InvoiceIssueModes.Draft };
        var api = new FakeEasyInvoice();
        var invoicer = new OrderInvoicer(store, new FakeInvoiceApi(), new FixedClock(Now), NullLogger<OrderInvoicer>.Instance, api, new PlainInvoiceProtector());
        return (store, api, invoicer, customer, order.Id);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
