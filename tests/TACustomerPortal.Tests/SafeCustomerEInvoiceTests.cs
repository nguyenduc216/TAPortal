using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using TACustomerPortal.Web.Services;
using TAPortal.Integrations.Tingee;
using static TACustomerPortal.Tests.SafeCustomerPaymentsTests;

namespace TACustomerPortal.Tests;

// Automatic e-invoice (MISA meInvoice, Viettel SInvoice since 2026-11-23) for paid QR orders (operator request 2026-11-06). No SQL and no network: an in-memory invoice
// store over the in-memory orders and a recording fake of the e-invoice API.
public sealed class SafeCustomerEInvoiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 6, 3, 0, 0, TimeSpan.Zero);

    // ---- invoice content -------------------------------------------------------------------------------
    [Fact]
    public void TheInvoiceCodeIsFixedPerOrderAndUniqueAcrossCompanies()
    {
        var id = Guid.Parse("3f2a9c1b-0000-0000-0000-000000000001");
        Assert.Equal("DH2611060001-3F2A9C1B", OrderInvoiceRules.InvoiceCode("DH261106-0001", id));
        Assert.Equal(OrderInvoiceRules.InvoiceCode("DH261106-0001", id), OrderInvoiceRules.InvoiceCode("DH261106-0001", id));
        Assert.NotEqual(OrderInvoiceRules.InvoiceCode("DH261106-0001", id), OrderInvoiceRules.InvoiceCode("DH261106-0001", Guid.NewGuid()));
        Assert.True(OrderInvoiceRules.InvoiceCode("DH261106-0001", Guid.NewGuid()).Length <= 40);
    }

    [Fact]
    public void BuyersAreInvoicedByTheirKind()
    {
        var settings = Ready(Guid.NewGuid());
        var date = new DateOnly(2026, 11, 6);
        var business = OrderInvoiceRules.Build(Job("BUSINESS", "Anh Nam", "Công ty TNHH Nam Phát", "0101234567", "ketoan@namphat.vn"), settings, date);
        Assert.Equal(("Công ty TNHH Nam Phát", "0101234567", null), (business.BuyerLegalName, business.BuyerTaxCode, business.BuyerName));
        Assert.Equal(("1", "C26TAA", 77L, 2, "2026-11-06"), (business.InvoicePattern, business.InvoiceSeries, business.AccountId!.Value, business.PaymentMethod!.Value, business.InvoiceDate));
        Assert.Equal(("Cà phê sữa", "Ly", "2", "35000", "8"), (business.Items[0].ItemName, business.Items[0].UnitName, business.Items[0].Quantity, business.Items[0].UnitPrice, business.Items[0].TaxRateCode));
        Assert.Contains("DH261106-0001", business.Note);

        var retail = OrderInvoiceRules.Build(Job("INDIVIDUAL", "Chị Lan", null, null, null), settings, date);
        Assert.Equal(("Chị Lan", null, null), (retail.BuyerName, retail.BuyerLegalName, retail.BuyerTaxCode));

        var household = OrderInvoiceRules.Build(Job("HOUSEHOLD", "Quán Bà Tư", null, "8001234567", null), settings, date);
        Assert.Equal(("Quán Bà Tư", "Quán Bà Tư", "8001234567"), (household.BuyerName, household.BuyerLegalName, household.BuyerTaxCode));

        var anonymous = OrderInvoiceRules.Build(Job(null, null, null, null, null), settings, date);
        Assert.Equal(OrderInvoiceRules.AnonymousBuyer, anonymous.BuyerName);
        Assert.Null(anonymous.BuyerTaxCode);

        // Operator 2026-12-03: a sale-page buyer who typed only the phone is a consumer: "Người mua không lấy hóa đơn".
        var consumer = OrderInvoiceRules.Build(Job("INDIVIDUAL", OrderInvoiceRules.PlaceholderName("0912345678"), null, null, null), settings, date);
        Assert.Equal((OrderInvoiceRules.AnonymousBuyer, (string?)null), (consumer.BuyerName, consumer.BuyerTaxCode));
    }

    // ---- issuing -------------------------------------------------------------------------------------
    [Fact]
    public async Task APaidOrderIsIssuedOnceAndEmailedToTheBuyer()
    {
        var (store, api, invoicer, customer, order) = Setup(buyerEmail: "ketoan@namphat.vn");
        Assert.Equal(1, await invoicer.RunOnceAsync());
        var o = store.Order(order);
        Assert.Equal((OrderInvoiceStatus.Issued, "0000123"), (o.InvoiceStatus, o.InvoiceNumber));
        Assert.NotNull(o.InvoiceEmailedAt);
        Assert.Single(api.Issued);
        Assert.Equal(o.InvoiceCode, api.Issued[0].InvoiceCode);
        Assert.Equal(["ketoan@namphat.vn"], api.Emails);
        // Issued orders are never due again.
        Assert.Equal(0, await invoicer.RunOnceAsync());
        Assert.Single(api.Issued);
        Assert.False((await invoicer.IssueAsync(customer, order, manual: true)).Issued);
        Assert.Single(api.Issued);
    }

    [Fact]
    public async Task OnlyOrdersPaidAfterAutoIssueWasTurnedOnAreInvoicedAutomatically()
    {
        var (store, api, invoicer, customer, order) = Setup();
        store.Settings[customer] = store.Settings[customer] with { AutoIssueFrom = Now.UtcDateTime.AddMinutes(5) };
        Assert.Equal(0, await invoicer.RunOnceAsync());
        store.Settings[customer] = store.Settings[customer] with { AutoIssueFrom = Now.UtcDateTime.AddDays(-1), AutoIssueEnabled = false };
        Assert.Equal(0, await invoicer.RunOnceAsync());
        store.Settings[customer] = store.Settings[customer] with { AutoIssueEnabled = true };
        store.Update(order, o => o with { AutoIssueInvoice = false });
        Assert.Equal(0, await invoicer.RunOnceAsync());
        Assert.Empty(api.Issued);
        // By hand it can still be issued.
        Assert.True((await invoicer.IssueAsync(customer, order, manual: true)).Issued);
    }

    [Fact]
    public async Task ALostAnswerNeverIssuesASecondInvoice()
    {
        var (store, api, invoicer, customer, order) = Setup();
        api.IssueErrors.Enqueue(new HttpRequestException("timeout"));
        api.IssueErrors.Enqueue(new TingeeApiException("2034", "Invoice code already issued"));
        Assert.Equal(OrderInvoiceStatus.Pending, (await invoicer.IssueAsync(customer, order, manual: false)).Status);
        var first = store.Order(order);
        Assert.Equal(OrderInvoiceStatus.Pending, first.InvoiceStatus);
        Assert.Equal(Now.UtcDateTime.AddMinutes(1), store.NextAttempt[order]);
        Assert.Equal(0, await invoicer.RunOnceAsync());   // waiting for the retry time
        store.NextAttempt[order] = Now.UtcDateTime;
        Assert.Equal(1, await invoicer.RunOnceAsync());
        var o = store.Order(order);
        Assert.Equal(OrderInvoiceStatus.Issued, o.InvoiceStatus);
        Assert.Equal(first.InvoiceCode, o.InvoiceCode);
        Assert.All(api.Issued, r => Assert.Equal(first.InvoiceCode, r.InvoiceCode));
        Assert.Contains("lần xuất trước", o.InvoiceError);
    }

    [Fact]
    public async Task RefusalsFailWithTheReasonAndCanBeIssuedAgainByHand()
    {
        var (store, api, invoicer, customer, order) = Setup();
        api.IssueErrors.Enqueue(new TingeeApiException("2037", "Tingee: invalid login"));
        var failed = await invoicer.IssueAsync(customer, order, manual: false);
        Assert.Equal(OrderInvoiceStatus.Failed, failed.Status);
        Assert.Contains("2037", store.Order(order).InvoiceError);
        Assert.Contains("sai thông tin đăng nhập MISA", store.Order(order).InvoiceError);
        Assert.Equal(0, await invoicer.RunOnceAsync());   // failed orders wait for the company
        Assert.True((await invoicer.IssueAsync(customer, order, manual: true)).Issued);
        Assert.Equal(2, api.Issued.Count);
        Assert.Equal(api.Issued[0].InvoiceCode, api.Issued[1].InvoiceCode);
    }

    [Fact]
    public async Task TemporaryFailuresStopRetryingAfterTheLimit()
    {
        var (store, api, invoicer, customer, order) = Setup();
        for (var i = 0; i < OrderInvoicer.MaxAutoAttempts; i++) api.IssueErrors.Enqueue(new HttpRequestException("down"));
        for (var i = 0; i < OrderInvoicer.MaxAutoAttempts; i++)
        {
            store.NextAttempt.Remove(order);
            await invoicer.RunOnceAsync();
        }
        Assert.Equal(OrderInvoiceStatus.Failed, store.Order(order).InvoiceStatus);
        Assert.Equal(OrderInvoicer.MaxAutoAttempts, api.Issued.Count);
    }

    [Fact]
    public async Task NothingIsIssuedWithoutAConnectedAccountAndTemplate()
    {
        var (store, api, invoicer, customer, order) = Setup();
        store.Settings[customer] = store.Settings[customer] with { InvoiceSeries = null };
        Assert.Equal(OrderInvoiceStatus.None, (await invoicer.IssueAsync(customer, order, manual: true)).Status);
        Assert.Equal(0, await invoicer.RunOnceAsync());
        Assert.Empty(api.Issued);
    }

    // Operator 2026-11-07: MISA refuses to sign (400 "CallSignServiceFail", no certificate usable for API issuing). The
    // order must not show an error: a draft with the same invoice code is created and the order is DRAFT.
    [Fact]
    public async Task WhenSigningFailsADraftIsCreatedInsteadOfAnError()
    {
        var (store, api, invoicer, customer, order) = Setup(buyerEmail: "ketoan@namphat.vn");
        api.IssueErrors.Enqueue(new TingeeApiException("400", "CallSignServiceFail"));
        var outcome = await invoicer.IssueAsync(customer, order, manual: false);
        Assert.Equal(OrderInvoiceStatus.Draft, outcome.Status);
        var o = store.Order(order);
        Assert.Equal(OrderInvoiceStatus.Draft, o.InvoiceStatus);
        Assert.Equal(OrderInvoiceRules.DraftNote(CustomerInvoiceProviders.Misa), o.InvoiceError);
        var draft = Assert.Single(api.Drafts);
        Assert.Equal((o.InvoiceCode, api.Issued[0].InvoiceCode), (draft.InvoiceCode, draft.InvoiceCode));
        Assert.Empty(api.Emails);                           // a draft is not sent to the buyer
        Assert.Equal(0, await invoicer.RunOnceAsync());     // and is not retried automatically
        Assert.Single(api.Issued);
    }

    [Fact]
    public async Task ADraftCanBeIssuedAgainByHandOnceSigningWorks()
    {
        var (store, api, invoicer, customer, order) = Setup();
        api.IssueErrors.Enqueue(new TingeeApiException("400", "CallSignServiceFail"));
        await invoicer.IssueAsync(customer, order, manual: false);
        // Still no usable certificate: the draft already holds the code (2034) and the order stays DRAFT.
        api.IssueErrors.Enqueue(new TingeeApiException("400", "CallSignServiceFail"));
        api.DraftErrors.Enqueue(new TingeeApiException("2034", "Invoice code already exists"));
        Assert.Equal(OrderInvoiceStatus.Draft, (await invoicer.IssueAsync(customer, order, manual: true)).Status);
        // The code is taken by the draft: never reported as issued.
        api.IssueErrors.Enqueue(new TingeeApiException("2034", "Invoice code already exists"));
        Assert.Equal(OrderInvoiceStatus.Draft, (await invoicer.IssueAsync(customer, order, manual: true)).Status);
        Assert.Equal(OrderInvoiceStatus.Draft, store.Order(order).InvoiceStatus);
        // Signing works now.
        var issued = await invoicer.IssueAsync(customer, order, manual: true);
        Assert.Equal((OrderInvoiceStatus.Issued, "0000123"), (store.Order(order).InvoiceStatus, issued.InvoiceNumber));
        Assert.All(api.Issued.Concat(api.Drafts), r => Assert.Equal(store.Order(order).InvoiceCode, r.InvoiceCode));
    }

    [Fact]
    public async Task OnlySigningFailuresBecomeDraftsAndAFailedDraftIsReported()
    {
        var (store, api, invoicer, customer, order) = Setup();
        api.IssueErrors.Enqueue(new TingeeApiException("400", "CallSignServiceFail"));
        api.DraftErrors.Enqueue(new TingeeApiException("2037", "invalid login"));
        Assert.Equal(OrderInvoiceStatus.Failed, (await invoicer.IssueAsync(customer, order, manual: false)).Status);
        Assert.Contains("2037", store.Order(order).InvoiceError);
        api.IssueErrors.Enqueue(new TingeeApiException("400", "Misa API error"));
        Assert.Equal(OrderInvoiceStatus.Failed, (await invoicer.IssueAsync(customer, order, manual: true)).Status);
        Assert.Single(api.Drafts);
        Assert.True(OrderInvoiceRules.IsSigningFailure(new TingeeApiException("400", "CallSignServiceFail")));
        Assert.False(OrderInvoiceRules.IsSigningFailure(new TingeeApiException("400", "Misa API error")));
    }

    // Operator 2026-12-01: an order set to "xuất hóa đơn nháp" gets a draft when paid, even with automatic issuing off.
    [Fact]
    public async Task AnOrderSetToDraftGetsADraftWhenPaid()
    {
        var (store, api, invoicer, customer, order) = Setup(buyerEmail: "ketoan@namphat.vn");
        store.Settings[customer] = store.Settings[customer] with { AutoIssueEnabled = false, IssueMode = InvoiceIssueModes.None };
        var i = store.Payments.Orders.FindIndex(x => x.Order.Id == order);
        store.Payments.Orders[i] = (customer, store.Payments.Orders[i].Order with { InvoiceIssueMode = InvoiceIssueModes.Draft });
        Assert.Equal(0, await invoicer.RunOnceAsync());
        Assert.Empty(api.Issued);
        Assert.Single(api.Drafts);
        Assert.Equal(OrderInvoiceStatus.Draft, store.Order(order).InvoiceStatus);
    }

    // "Hoàn thành đơn" (operator 2026-12-01): one order can ask for a draft (or a signed invoice) whatever the settings say.
    [Fact]
    public async Task OneOrderCanAskForADraftOrASignedInvoice()
    {
        var (store, api, invoicer, customer, order) = Setup(buyerEmail: "ketoan@namphat.vn");
        var draft = await invoicer.IssueAsync(customer, order, manual: true, mode: InvoiceIssueModes.Draft);
        Assert.Equal(OrderInvoiceStatus.Draft, draft.Status);
        Assert.Empty(api.Issued);
        Assert.Single(api.Drafts);
        Assert.Equal(InvoiceIssueModes.Signed, store.Settings[customer].Mode);   // the settings are not changed

        (store, api, invoicer, customer, order) = Setup(buyerEmail: "ketoan@namphat.vn");
        store.Settings[customer] = store.Settings[customer] with { IssueMode = InvoiceIssueModes.Draft };
        Assert.Equal(OrderInvoiceStatus.Issued, (await invoicer.IssueAsync(customer, order, manual: true, mode: InvoiceIssueModes.Signed)).Status);
        Assert.Single(api.Issued);
        Assert.Empty(api.Drafts);
    }

    // Operator 2026-11-07: without MISA's HSM the company chooses drafts, approved and signed by hand on MISA.
    [Fact]
    public async Task InDraftModePaidOrdersGetADraftAndNothingIsSigned()
    {
        var (store, api, invoicer, customer, order) = Setup(buyerEmail: "ketoan@namphat.vn");
        store.Settings[customer] = store.Settings[customer] with { IssueMode = InvoiceIssueModes.Draft };
        Assert.Equal(0, await invoicer.RunOnceAsync());     // no invoice issued
        Assert.Empty(api.Issued);
        Assert.Single(api.Drafts);
        var o = store.Order(order);
        Assert.Equal((OrderInvoiceStatus.Draft, OrderInvoiceRules.ManualDraftNote(CustomerInvoiceProviders.Misa)), (o.InvoiceStatus, o.InvoiceError));
        Assert.Equal(o.InvoiceCode, api.Drafts[0].InvoiceCode);
        Assert.Empty(api.Emails);
        Assert.Equal(0, await invoicer.RunOnceAsync());
        Assert.Single(api.Drafts);
        // NONE: nothing automatic; settings saved before the mode existed follow AutoIssueEnabled.
        Assert.Equal(InvoiceIssueModes.Signed, (store.Settings[customer] with { IssueMode = null }).Mode);
        Assert.Equal(InvoiceIssueModes.None, (store.Settings[customer] with { IssueMode = null, AutoIssueEnabled = false }).Mode);
    }

    // ---- Customer Portal -------------------------------------------------------------------------------
    [Fact]
    public async Task TheSettingsPageWarnsAboutHsmAndOffersThreeWaysToIssue()
    {
        var invoices = new MemoryInvoiceStore();
        using var f = Factory("OWNER", out var payments, out _, invoiceStore: invoices, invoiceApi: new FakeInvoiceApi());
        payments.Merchants[A] = 9001;
        invoices.Settings[A] = Ready(A) with { AutoIssueEnabled = false, AutoIssueFrom = null };
        var c = Client(f);
        var page = WebUtility.HtmlDecode(await c.GetStringAsync("/einvoice"));
        Assert.Contains("Ký số tự động cần chữ ký số HSM của MISA", page);
        Assert.Contains("Đã có chữ ký số từ xa — ký số và phát hành tự động", page);
        Assert.Contains("Chưa có chữ ký số từ xa — xuất hóa đơn nháp, duyệt thủ công", page);
        Assert.Contains("Không xuất hóa đơn tự động", page);
        Assert.Contains("value=\"NONE\" checked", page);

        // No HSM yet: drafts. Nothing is recorded as confirmed.
        var token = await Token(c, "/einvoice");
        var r = await Post(c, "/einvoice/save", token, new() { ["Template.Pattern"] = "1", ["Template.Series"] = "C26TAA", ["Template.IssueMode"] = "DRAFT" });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        var s = invoices.Settings[A];
        Assert.Equal((InvoiceIssueModes.Draft, true, null), (s.Mode, s.AutoIssueEnabled, s.HsmConfirmedAt));
        Assert.NotNull(s.AutoIssueFrom);
        Assert.Contains("Tự động xuất nháp", WebUtility.HtmlDecode(await c.GetStringAsync("/einvoice")));

        // HSM bought: the choice is recorded with who and when, and kept when the mode changes later.
        r = await Post(c, "/einvoice/save", token, new() { ["Template.Pattern"] = "1", ["Template.Series"] = "C26TAA", ["Template.IssueMode"] = "SIGNED" });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        s = invoices.Settings[A];
        Assert.Equal(InvoiceIssueModes.Signed, s.Mode);
        Assert.NotNull(s.HsmConfirmedAt);
        Assert.NotNull(s.HsmConfirmedBy);
        Assert.Contains("Đã xác nhận lúc", WebUtility.HtmlDecode(await c.GetStringAsync("/einvoice")));
        var confirmed = s.HsmConfirmedAt;
        r = await Post(c, "/einvoice/save", token, new() { ["Template.Pattern"] = "1", ["Template.Series"] = "C26TAA", ["Template.IssueMode"] = "NONE" });
        s = invoices.Settings[A];
        Assert.Equal((InvoiceIssueModes.None, false, confirmed), (s.Mode, s.AutoIssueEnabled, s.HsmConfirmedAt));
        r = await Post(c, "/einvoice/save", token, new() { ["Template.Pattern"] = "1", ["Template.Series"] = "C26TAA", ["Template.IssueMode"] = "AUTO" });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task OrderDetailsOpensTheCustomerAndTheInvoiceEmailSent()
    {
        using var f = Factory("OWNER", out var payments, out _);
        var contact = new Contact(Guid.NewGuid(), "KH001", "Anh Nam", "Công ty TNHH Nam Phát", "0101234567", "0901234567", "ketoan@namphat.vn", "12 Lê Lợi", null, true, BuyerTypes.Business);
        payments.Contacts.Add((A, contact));
        var order = PaidOrder() with { ContactId = contact.Id, ContactName = contact.Name, InvoiceStatus = OrderInvoiceStatus.Issued, InvoiceNumber = "0000123",
            InvoiceIssuedAt = Now.UtcDateTime, InvoiceEmailedAt = Now.UtcDateTime };
        payments.Orders.Add((A, order));
        var page = WebUtility.HtmlDecode(await Client(f).GetStringAsync($"/orders/details/{order.Id}"));
        Assert.Contains("data-cp-show-dialog=\"contactDialog\"", page);
        Assert.Contains("id=\"contactDialog\"", page);
        Assert.Contains("Công ty TNHH Nam Phát", page);
        Assert.Contains("mailto:ketoan@namphat.vn", page);
        Assert.Contains($"/contacts/edit/{contact.Id}", page, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Xem email đã gửi", page);
        Assert.Contains("id=\"invoiceEmailDialog\"", page);
        Assert.Contains("Thông báo phát hành hóa đơn điện tử số 0000123", page);

        // A walk-in order has no customer to open, and no email note without an email sent.
        var walkIn = PaidOrder();
        payments.Orders.Add((A, walkIn));
        page = WebUtility.HtmlDecode(await Client(f).GetStringAsync($"/orders/details/{walkIn.Id}"));
        Assert.Contains("Khách lẻ", page);
        Assert.DoesNotContain("id=\"contactDialog\"", page);
        Assert.DoesNotContain("id=\"invoiceEmailDialog\"", page);
    }

    [Fact]
    public async Task APaidOrderShowsItsTimelineAndNoQr()
    {
        using var f = Factory("OWNER", out var payments, out _);
        var contact = new Contact(Guid.NewGuid(), "KH001", "Anh Nam", null, null, "0901234567", "ketoan@namphat.vn", null, null, true);
        payments.Contacts.Add((A, contact));
        var order = PaidOrder() with { ContactId = contact.Id, InvoiceStatus = OrderInvoiceStatus.Issued, InvoiceNumber = "0000123", InvoiceIssuedAt = Now.UtcDateTime,
            InvoiceEmailedAt = Now.UtcDateTime, PartnerPaidAmount = 75_600, PartnerCheckedAt = Now.UtcDateTime };
        payments.Orders.Add((A, order));
        payments.Activity[order.Id] = new(
            [new(1, 50_000, Now.UtcDateTime.AddMinutes(-30), "MATCHED", null), new(2, 25_600, Now.UtcDateTime.AddMinutes(-5), "MATCHED", "TT-261128-0001")],
            [new(2, "SMTP", "ketoan@namphat.vn", "SENT", Now.UtcDateTime, Now.UtcDateTime, "Đã nhận thanh toán", "Kính gửi Anh Nam, đã nhận 25.600 đ.", null),
             new(2, "ZALO_OA", "84901234567", "FAILED", Now.UtcDateTime, null, null, "Đơn DH261106-0001 đã nhận 25.600 đ", "quota")]);
        var page = WebUtility.HtmlDecode(await Client(f).GetStringAsync($"/orders/details/{order.Id}"));
        Assert.Contains("data-cp-qr-paid", page);
        Assert.Contains("Đã chuyển khoản thành công", page);
        Assert.Contains("2 lần thanh toán", page);
        Assert.Contains("(qua phiếu thu TT-261128-0001)", page);
        Assert.Contains("data-cp-step=\"paid\" data-cp-step-state=\"Done\"", page);
        Assert.Contains("data-cp-step=\"matched\" data-cp-step-state=\"Done\"", page);
        Assert.Contains("data-cp-step=\"notified\" data-cp-step-state=\"Stopped\"", page);   // the Zalo message failed
        Assert.Contains("data-cp-step=\"invoice\" data-cp-step-state=\"Done\"", page);
        Assert.Contains("data-cp-step=\"invoice-email\" data-cp-step-state=\"Done\"", page);
        Assert.Contains("id=\"noticeDialog\"", page);
        Assert.Contains("Kính gửi Anh Nam, đã nhận 25.600 đ.", page);

        // An unpaid order without automatic invoicing: payment waits, the invoice step does not apply.
        var unpaid = PaidOrder() with { PaidAmount = 0, Status = OrderStatus.Awaiting, AutoIssueInvoice = false };
        payments.Orders.Add((A, unpaid));
        page = WebUtility.HtmlDecode(await Client(f).GetStringAsync($"/orders/details/{unpaid.Id}"));
        Assert.DoesNotContain("data-cp-qr-paid", page);
        Assert.Contains("data-cp-step=\"created\" data-cp-step-state=\"Done\"", page);   // its QR exists
        Assert.Contains("Đã tạo QR / link thanh toán", page);   // status first, then the time; no amount on the timeline
        Assert.DoesNotContain("<span class=\"cp-flow__line\">Số tiền", page);
        Assert.Contains("data-cp-step=\"paid\" data-cp-step-state=\"Todo\"", page);
        Assert.Contains("data-cp-step=\"invoice\" data-cp-step-state=\"Skipped\"", page);
        Assert.DoesNotContain("data-cp-step=\"invoice-email\"", page);

        // Saved but no QR yet (operator 2026-11-30): "Tạo đơn hàng" is not done until the QR / payment link is created.
        var draft = unpaid with { Id = Guid.NewGuid(), Status = OrderStatus.Draft, QrPayload = null };
        payments.Orders.Add((A, draft));
        page = WebUtility.HtmlDecode(await Client(f).GetStringAsync($"/orders/details/{draft.Id}"));
        Assert.Contains("data-cp-step=\"created\" data-cp-step-state=\"Todo\"", page);
        Assert.Contains("Đã lưu, chưa tạo QR", page);
        // Operator 2026-11-30: the step links to the confirmation; the panel is folded with "Tạo QR" on its title row; the
        // confirmation says the order can then only be cancelled; no payment link before the QR.
        Assert.Contains("class=\"cp-flow__cta\" data-cp-show-dialog=\"issueQrDialog\"", page);
        Assert.Contains("<details class=\"cp-card__foot cp-reissue\" data-cp-reissue>", page);
        Assert.Contains("data-cp-show-dialog=\"issueQrDialog\" data-cp-issue-qr", page);
        Assert.Contains("id=\"issueQrDialog\"", page);
        Assert.Contains("không sửa được nữa", page);
        Assert.Contains("form=\"issueQrForm\"", page);
        Assert.DoesNotContain("data-cp-paylink", page);
    }

    [Fact]
    public async Task SavedTemplatesListThePerProviderTemplatesAndPickTheDefault()
    {
        var invoices = new MemoryInvoiceStore();
        using var f = Factory("OWNER", out var payments, out _, invoiceStore: invoices);
        invoices.Payments = payments;
        payments.Merchants[A] = 9001;
        invoices.Settings[A] = Ready(A) with { InvoicePattern = "1", InvoiceSeries = "C26TAA" };
        var c = Client(f);
        // The template set before the list existed shows as the default.
        var page = WebUtility.HtmlDecode(await c.GetStringAsync("/einvoice"));
        Assert.Contains("data-cp-saved-templates", page);
        Assert.Contains("1C26TAA", page);
        Assert.Contains("Đang mặc định", page);

        Assert.Contains("data-cp-show-dialog=\"addTemplateDialog\"", page);
        Assert.DoesNotContain("data-cp-template-fields", page);   // with a list, new templates come from the "Thêm mẫu" dialog

        // "Thêm mẫu" adds to the list without changing the default, unless asked to.
        var token = await Token(c, "/einvoice");
        var r = await Post(c, "/einvoice/addtemplate", token, new() { ["pattern"] = "1", ["series"] = "c26tab", ["makeDefault"] = "false" });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal("C26TAA", invoices.Settings[A].InvoiceSeries);
        Assert.Equal(["C26TAB"], invoices.Saved.Select(x => x.Template.Series));
        r = await Post(c, "/einvoice/addtemplate", token, new() { ["pattern"] = "1", ["series"] = "C26TAB", ["makeDefault"] = "true" });
        Assert.Equal(("1", "C26TAB"), (invoices.Settings[A].InvoicePattern, invoices.Settings[A].InvoiceSeries));
        Assert.True(invoices.Saved.Single().Template.IsDefault);
        await Post(c, "/einvoice/addtemplate", token, new() { ["pattern"] = "1", ["series"] = "C26 TA!" });   // invalid: nothing added
        Assert.Single(invoices.Saved);
        invoices.Saved.Insert(0, (A, new(Guid.NewGuid(), invoices.Settings[A].Provider, SavedInvoiceTemplate.Live, "1", "C26TAA", DateTime.UtcNow.AddDays(-1))));

        // Picking a saved one makes it the default again.
        r = await Post(c, "/einvoice/save", token, new() { ["Template.Choice"] = "1|C26TAA", ["Template.Pattern"] = "1", ["Template.Series"] = "C26TAB", ["Template.IssueMode"] = "NONE" });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal("C26TAA", invoices.Settings[A].InvoiceSeries);

        // The default cannot be removed; another one can.
        var inUse = invoices.Saved.Single(x => x.Template.Series == "C26TAA").Template.Id;
        await Post(c, "/einvoice/deletetemplate", token, new() { ["templateId"] = inUse.ToString() });
        Assert.Equal(2, invoices.Saved.Count);
        var other = invoices.Saved.Single(x => x.Template.Series == "C26TAB").Template.Id;
        r = await Post(c, "/einvoice/deletetemplate", token, new() { ["templateId"] = other.ToString() });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal(["C26TAA"], invoices.Saved.Select(x => x.Template.Series));
    }

    [Fact]
    public async Task ProviderCardsShowEachProvidersLogo()
    {
        var invoices = new MemoryInvoiceStore();
        using var f = Factory("OWNER", out var payments, out _, invoiceStore: invoices);
        invoices.Payments = payments;
        payments.Merchants[A] = 9001;
        var c = Client(f);
        var page = await c.GetStringAsync("/einvoice");
        foreach (var file in new[] { "misa.svg", "s-invoice.png", "softdreams.png" })
        {
            Assert.Contains($"/images/einvoice/{file}", page);
            Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/images/einvoice/{file}")).StatusCode);
        }
    }

    [Fact]
    public async Task ADraftOrderShowsItsStatusWithoutAnError()
    {
        var api = new FakeInvoiceApi();
        var invoices = new MemoryInvoiceStore();
        using var f = Factory("OWNER", out var payments, out _, invoiceStore: invoices, invoiceApi: api);
        invoices.Payments = payments;
        payments.Merchants[A] = 9001;
        var order = PaidOrder() with { AutoIssueInvoice = false };
        payments.Orders.Add((A, order));
        invoices.Settings[A] = Ready(A);
        var c = Client(f);
        api.IssueErrors.Enqueue(new TingeeApiException("400", "CallSignServiceFail"));
        var r = await Post(c, $"/orders/issueinvoice/{order.Id}", await Token(c, $"/orders/details/{order.Id}"), []);
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        var page = WebUtility.HtmlDecode(await c.GetStringAsync($"/orders/details/{order.Id}"));
        Assert.Contains("Đã tạo hóa đơn nháp", page);
        Assert.DoesNotContain("role=\"alert\" data-ta-toast", page);
        Assert.Contains("Đã xuất nháp", page);
        Assert.Contains("Xem bản nháp PDF", page);
        Assert.Contains("Xuất lại hóa đơn", page);
        Assert.DoesNotContain("CallSignServiceFail", page);
        Assert.DoesNotContain("cp-error\" style=\"margin-top:10px\" data-cp-invoice-error", page);
        Assert.Contains("Đã xuất nháp", WebUtility.HtmlDecode(await c.GetStringAsync("/orders")));
        Assert.Equal("application/pdf", (await c.GetAsync($"/orders/invoicepdf/{order.Id}")).Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task TheCompanyConnectsMisaWithoutTheTPortalKeepingThePassword()
    {
        var invoices = new MemoryInvoiceStore();
        var api = new FakeInvoiceApi();
        using var f = Factory("OWNER", out var payments, out _, invoiceStore: invoices, invoiceApi: api);
        payments.Merchants[A] = 9001;
        var c = Client(f);
        var page = WebUtility.HtmlDecode(await c.GetStringAsync("/einvoice"));
        Assert.Contains("Kết nối phần mềm hóa đơn", page);
        Assert.Contains("MISA meInvoice", page);
        Assert.Contains("value=\"0101234567\"", page);   // the company's tax code is offered

        var token = await Token(c, "/einvoice");
        var r = await Post(c, "/einvoice/connect", token, new() { ["Account.TaxCode"] = "0101234567", ["Account.Username"] = "ketoan@a.vn", ["Account.Password"] = "Secret#123" });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        var saved = Assert.Single(api.Saved);
        Assert.Equal((TingeeInvoiceProviders.Misa, 9001L, "Secret#123", true), (saved.Provider, saved.MerchantId!.Value, saved.Password, saved.IsDefault));
        var s = invoices.Settings[A];
        Assert.Equal((78L, "0101234567", "ketoan@a.vn"), (s.ProviderAccountId!.Value, s.ProviderTaxCode, s.ProviderUsername));
        Assert.DoesNotContain("Secret#123", System.Text.Json.JsonSerializer.Serialize(s));
        Assert.DoesNotContain("Secret#123", await c.GetStringAsync("/einvoice"));

        // Templates from MISA, then automatic invoices on.
        token = await Token(c, "/einvoice");
        var list = WebUtility.HtmlDecode(await (await Post(c, "/einvoice/templates", token, [])).Content.ReadAsStringAsync());
        Assert.Contains("C26TAB", list);
        r = await Post(c, "/einvoice/save", token, new() { ["Template.Choice"] = "1|C26TAB", ["Template.AutoIssueEnabled"] = "true", ["Template.SendEmail"] = "true" });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        s = invoices.Settings[A];
        Assert.Equal(("1", "C26TAB", true), (s.InvoicePattern, s.InvoiceSeries, s.AutoIssueEnabled));
        Assert.NotNull(s.AutoIssueFrom);
        var on = WebUtility.HtmlDecode(await c.GetStringAsync("/einvoice"));
        Assert.Contains("Đang tự động xuất", on);
        Assert.DoesNotContain("Tingee", on, StringComparison.OrdinalIgnoreCase);
    }

    // Production 2026-11-06: MISA returns the template id as a GUID (invoice-templates), and a draft with mẫu số "1" is
    // refused ("Misa API error"). Picking that template must save the whole 36-character id.
    [Fact]
    public async Task AMisaTemplateIdentifiedByAGuidCanBePickedAndSaved()
    {
        var invoices = new MemoryInvoiceStore();
        using var f = Factory("OWNER", out var payments, out _, invoiceStore: invoices, invoiceApi: new FakeInvoiceApi());
        payments.Merchants[A] = 9001;
        var c = Client(f);
        var token = await Token(c, "/einvoice");
        await Post(c, "/einvoice/connect", token, new() { ["Account.TaxCode"] = "0101234567", ["Account.Username"] = "ketoan@a.vn", ["Account.Password"] = "Secret#123" });
        const string id = "245b1d28-63dc-4288-b009-904ab8f848a0";
        token = await Token(c, "/einvoice");
        var r = await Post(c, "/einvoice/save", token, new() { ["Template.Choice"] = id + "|1C26TTA" });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal((id, "1C26TTA"), (invoices.Settings[A].InvoicePattern, invoices.Settings[A].InvoiceSeries));
        token = await Token(c, "/einvoice");
        r = await Post(c, "/einvoice/save", token, new() { ["Template.Pattern"] = id, ["Template.Series"] = "1C26TTA" });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
    }

    [Fact]
    public async Task AutomaticInvoicesNeedAConnectedAccountAndATemplate()
    {
        var invoices = new MemoryInvoiceStore();
        using var f = Factory("OWNER", out var payments, out _, invoiceStore: invoices);
        payments.Merchants[A] = 9001;
        var c = Client(f);
        var token = await Token(c, "/einvoice");
        var r = await Post(c, "/einvoice/save", token, new() { ["Template.Pattern"] = "1", ["Template.Series"] = "C26TAA", ["Template.AutoIssueEnabled"] = "true" });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.False(invoices.Settings.ContainsKey(A));
        invoices.Settings[A] = CustomerInvoiceSettings.Empty(A) with { ProviderAccountId = 78 };
        r = await Post(c, "/einvoice/save", token, new() { ["Template.Pattern"] = "1", ["Template.Series"] = "", ["Template.AutoIssueEnabled"] = "true" });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.False(invoices.Settings[A].AutoIssueEnabled);
    }

    [Fact]
    public async Task MembersSeeTheSettingsButCannotChangeThem()
    {
        var invoices = new MemoryInvoiceStore();
        var api = new FakeInvoiceApi();
        using var f = Factory("VIEWER", out var payments, out _, invoiceStore: invoices, invoiceApi: api);
        payments.Merchants[A] = 9001;
        var c = Client(f);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/einvoice")).StatusCode);
        var token = await Token(c, "/einvoice");
        foreach (var path in new[] { "/einvoice/connect", "/einvoice/disconnect", "/einvoice/templates", "/einvoice/save", "/einvoice/preview" })
            Assert.NotEqual(HttpStatusCode.Redirect, (await Post(c, path, token, new() { ["Account.TaxCode"] = "0101234567", ["Account.Username"] = "x", ["Account.Password"] = "y" })).StatusCode);
        Assert.Empty(api.Saved);
        Assert.False(invoices.Settings.ContainsKey(A));
    }

    [Fact]
    public async Task APaidOrderCanBeInvoicedFromItsPageAndThePdfOpened()
    {
        var api = new FakeInvoiceApi();
        MemoryInvoiceStore? invoices = null;
        using var f = Factory("OWNER", out var payments, out _, invoiceStore: invoices = new MemoryInvoiceStore(), invoiceApi: api);
        invoices.Payments = payments;
        payments.Merchants[A] = 9001;
        var order = PaidOrder() with { AutoIssueInvoice = false };
        payments.Orders.Add((A, order));
        var c = Client(f);
        Assert.Contains("Kết nối phần mềm hóa đơn", WebUtility.HtmlDecode(await c.GetStringAsync($"/orders/details/{order.Id}")));

        invoices.Settings[A] = Ready(A);
        var page = WebUtility.HtmlDecode(await c.GetStringAsync($"/orders/details/{order.Id}"));
        Assert.Contains("Xuất hóa đơn", page);
        var r = await Post(c, $"/orders/issueinvoice/{order.Id}", await Token(c, $"/orders/details/{order.Id}"), []);
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Single(api.Issued);
        page = WebUtility.HtmlDecode(await c.GetStringAsync($"/orders/details/{order.Id}"));
        Assert.Contains("Đã xuất hóa đơn", page);
        Assert.Contains("0000123", page);
        var pdf = await c.GetAsync($"/orders/invoicepdf/{order.Id}");
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
        Assert.Equal(invoices.Order(order.Id).InvoiceCode, api.Downloads.Single());
    }

    // ---- Viettel SInvoice (operator 2026-11-23) ---------------------------------------------------------
    [Fact]
    public async Task TheCompanyCanConnectViettelSInvoiceAndSwitchingProviderStartsOver()
    {
        var invoices = new MemoryInvoiceStore();
        var api = new FakeInvoiceApi();
        using var f = Factory("OWNER", out var payments, out _, invoiceStore: invoices, invoiceApi: api);
        payments.Merchants[A] = 9001;
        invoices.Settings[A] = Ready(A);   // MISA, account 77, template C26TAA, automatic
        var c = Client(f);
        var token = await Token(c, "/einvoice");
        var r = await Post(c, "/einvoice/connect", token, new()
        {
            ["Account.Provider"] = TingeeInvoiceProviders.SInvoice, ["Account.TaxCode"] = "0109999999", ["Account.Username"] = "api-user", ["Account.Password"] = "Secret#123"
        });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        var saved = Assert.Single(api.Saved);
        Assert.Equal((TingeeInvoiceProviders.SInvoice, (long?)null), (saved.Provider, saved.Id));   // a new account at the partner
        Assert.Equal([77L], api.Deleted);                                                             // the MISA one is removed
        var s = invoices.Settings[A];
        Assert.Equal((TingeeInvoiceProviders.SInvoice, 78L, null, null, false), (s.Provider, s.ProviderAccountId!.Value, s.InvoicePattern, s.InvoiceSeries, s.AutoIssueEnabled));

        var page = WebUtility.HtmlDecode(await c.GetStringAsync("/einvoice"));
        Assert.Contains("data-cp-einvoice-provider>Viettel SInvoice", page);
        Assert.Contains("Ký số tự động cần chữ ký số từ xa của Viettel-CA", page);
        Assert.Contains("Lấy mẫu hóa đơn từ Viettel", page);
        Assert.Contains("data-cp-no-email", page);
        Assert.DoesNotContain("Gửi hóa đơn qua email cho người mua", page);
        Assert.DoesNotContain("Tingee", page, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task OnlyOfferedProvidersCanBeConnected()
    {
        var invoices = new MemoryInvoiceStore();
        var api = new FakeInvoiceApi();
        using var f = Factory("OWNER", out var payments, out _, invoiceStore: invoices, invoiceApi: api);
        payments.Merchants[A] = 9001;
        var c = Client(f);
        var r = await Post(c, "/einvoice/connect", await Token(c, "/einvoice"), new()
        {
            ["Account.Provider"] = TingeeInvoiceProviders.Bkav, ["Account.TaxCode"] = "0101234567", ["Account.Username"] = "x", ["Account.Password"] = "y"
        });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Empty(api.Saved);
        Assert.False(invoices.Settings.ContainsKey(A));
        Assert.Equal([TingeeInvoiceProviders.Misa, TingeeInvoiceProviders.SInvoice, CustomerInvoiceProviders.SoftDreamsCode], CustomerInvoiceProviders.All.Select(p => p.Code));
    }

    [Fact]
    public async Task ViettelInvoicesAreIssuedWithoutTheEmailItCannotSend()
    {
        var (store, api, invoicer, customer, order) = Setup(buyerEmail: "ketoan@namphat.vn");
        store.Settings[customer] = store.Settings[customer] with { Provider = TingeeInvoiceProviders.SInvoice };
        Assert.Equal(1, await invoicer.RunOnceAsync());
        Assert.Equal(OrderInvoiceStatus.Issued, store.Order(order).InvoiceStatus);
        Assert.Empty(api.Emails);
        Assert.Null(store.Order(order).InvoiceEmailedAt);
    }

    [Fact]
    public async Task ViettelRefusalsNameViettelNotMisa()
    {
        var (store, api, invoicer, customer, order) = Setup();
        store.Settings[customer] = store.Settings[customer] with { Provider = TingeeInvoiceProviders.SInvoice };
        api.IssueErrors.Enqueue(new TingeeApiException("2037", "invalid login"));
        await invoicer.IssueAsync(customer, order, manual: false);
        Assert.Contains("sai thông tin đăng nhập Viettel", store.Order(order).InvoiceError);
        Assert.DoesNotContain("MISA", store.Order(order).InvoiceError);
    }

    // ---- readiness for fully automatic invoices (operator 2026-11-23) -----------------------------------
    [Fact]
    public void TheSeriesYearFollowsThongTu78()
    {
        Assert.Equal(2026, InvoiceReadiness.Year("C26TAA"));
        Assert.Equal(2026, InvoiceReadiness.Year("1C26TTA"));
        Assert.Equal(2025, InvoiceReadiness.Year("k25tyy"));
        Assert.Null(InvoiceReadiness.Year("AA/26E"));
        Assert.Null(InvoiceReadiness.Year(null));
    }

    [Fact]
    public void TheChecklistShowsWhatStandsBetweenTheCompanyAndAutomaticSignedInvoices()
    {
        var customer = Guid.NewGuid();
        var nov = new DateOnly(2026, 11, 23);
        string State(IReadOnlyList<InvoiceReadinessItem> items, string key) => items.Single(i => i.Key == key).State;

        var empty = InvoiceReadiness.Check(CustomerInvoiceSettings.Empty(customer), nov, InvoiceSigningHealth.None);
        Assert.Equal((InvoiceReadinessItem.Todo, InvoiceReadinessItem.Todo, InvoiceReadinessItem.Todo), (State(empty, "account"), State(empty, "template"), State(empty, "signing")));
        Assert.DoesNotContain(empty, i => i.Key == "series-year");

        // Signed mode, issued without a failure since: fully automatic.
        var signed = Ready(customer) with { IssueMode = InvoiceIssueModes.Signed };
        var ok = InvoiceReadiness.Check(signed, nov, new(nov.ToDateTime(TimeOnly.MinValue), null));
        Assert.True(InvoiceReadiness.FullyAutomatic(ok));

        // Not yet tried: works, but unproven.
        Assert.Equal(InvoiceReadinessItem.Warn, State(InvoiceReadiness.Check(signed, nov, InvoiceSigningHealth.None), "signing"));
        // The last attempt could not be signed (draft created instead): the company must fix its signature.
        var failed = InvoiceReadiness.Check(signed, nov, new(new DateTime(2026, 11, 1), new DateTime(2026, 11, 20)));
        Assert.Equal(InvoiceReadinessItem.Todo, State(failed, "signing"));
        Assert.Contains("Viettel-CA", InvoiceReadiness.Check(signed with { Provider = TingeeInvoiceProviders.SInvoice }, nov, new(null, new DateTime(2026, 11, 20)))
            .Single(i => i.Key == "signing").Detail);
        // Drafts: works, not fully automatic.
        Assert.Equal(InvoiceReadinessItem.Warn, State(InvoiceReadiness.Check(signed with { IssueMode = InvoiceIssueModes.Draft }, nov, InvoiceSigningHealth.None), "signing"));

        // Ký hiệu năm: C26 is fine in 2026, a reminder in December, wrong from 2027.
        Assert.Equal(InvoiceReadinessItem.Ok, State(ok, "series-year"));
        Assert.Equal(InvoiceReadinessItem.Warn, State(InvoiceReadiness.Check(signed, new DateOnly(2026, 12, 2), InvoiceSigningHealth.None), "series-year"));
        var stale = InvoiceReadiness.Check(signed, new DateOnly(2027, 1, 2), InvoiceSigningHealth.None);
        Assert.Equal(InvoiceReadinessItem.Todo, State(stale, "series-year"));
        Assert.Contains("năm 2027", stale.Single(i => i.Key == "series-year").Detail);
    }

    [Fact]
    public async Task ASigningFailureShowsOnTheChecklist()
    {
        var invoices = new MemoryInvoiceStore();
        var api = new FakeInvoiceApi();
        using var f = Factory("OWNER", out var payments, out _, invoiceStore: invoices, invoiceApi: api);
        invoices.Payments = payments;
        payments.Merchants[A] = 9001;
        invoices.Settings[A] = Ready(A) with { IssueMode = InvoiceIssueModes.Signed };
        var order = PaidOrder() with { AutoIssueInvoice = false };
        payments.Orders.Add((A, order));
        var c = Client(f);
        var page = WebUtility.HtmlDecode(await c.GetStringAsync("/einvoice"));
        Assert.Contains("Sẵn sàng xuất tự động", page);
        Assert.Contains("data-cp-check=\"signing\" data-cp-state=\"warn\"", page);
        Assert.Contains("Các bước để xuất hóa đơn tự động", page);

        api.IssueErrors.Enqueue(new TingeeApiException("400", "CallSignServiceFail"));
        await Post(c, $"/orders/issueinvoice/{order.Id}", await Token(c, $"/orders/details/{order.Id}"), []);
        Assert.Equal(OrderInvoiceStatus.Draft, invoices.Order(order.Id).InvoiceStatus);
        page = WebUtility.HtmlDecode(await c.GetStringAsync("/einvoice"));
        Assert.Contains("data-cp-check=\"signing\" data-cp-state=\"todo\"", page);
        Assert.Contains("Lần xuất gần nhất chưa ký số được", page);
    }

    // ---- helpers ---------------------------------------------------------------------------------------
    internal static CustomerInvoiceSettings Ready(Guid customer) =>
        new(customer, TingeeInvoiceProviders.Misa, 77, "0109999999", "ketoan@seller.vn", "1", "C26TAA", true, true, Now.UtcDateTime.AddDays(-1), Now.UtcDateTime.AddDays(-1));

    private static OrderInvoiceJob Job(string? type, string? name, string? legal, string? tax, string? email) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "DH261106-0001", "Bàn 5", "DH2611060001-ABCDEF12", 1, 9001, type, name, legal, tax, "1 Lê Lợi", "0901234567", email,
            [new(1, "Cà phê sữa", "Ly", 2, 35_000, "8")]);

    private static Order PaidOrder() =>
        new(Guid.NewGuid(), "DH261106-0001", null, null, null, "Bàn 5", 75_600, 75_600, OrderStatus.Paid, null, null, null, null, 1440, null, true, OrderInvoiceStatus.Pending, null,
            Now.UtcDateTime.AddHours(-1), [OrderMath.Line(1, "Cà phê sữa", "Ly", 2, 35_000, "8")]);

    private static (MemoryInvoiceStore Store, FakeInvoiceApi Api, OrderInvoicer Invoicer, Guid Customer, Guid Order) Setup(string? buyerEmail = null)
    {
        var payments = new MemoryPaymentStore();
        var customer = Guid.NewGuid();
        var contact = new Contact(Guid.NewGuid(), "KH001", "Anh Nam", "Công ty TNHH Nam Phát", "0101234567", null, buyerEmail, null, null, true, BuyerTypes.Business);
        payments.Contacts.Add((customer, contact));
        payments.Merchants[customer] = 9001;
        var order = PaidOrder() with { ContactId = contact.Id };
        payments.Orders.Add((customer, order));
        var store = new MemoryInvoiceStore { Payments = payments, PaidAt = { [order.Id] = Now.UtcDateTime } };
        store.Settings[customer] = Ready(customer);
        var api = new FakeInvoiceApi();
        return (store, api, new OrderInvoicer(store, api, new FixedClock(Now), NullLogger<OrderInvoicer>.Instance), customer, order.Id);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    /// <summary>Invoice settings plus the invoice columns of the in-memory orders of <see cref="Payments"/>.</summary>
    public sealed class MemoryInvoiceStore : IOrderInvoiceStore
    {
        public MemoryPaymentStore Payments { get; set; } = new();
        public Dictionary<Guid, CustomerInvoiceSettings> Settings { get; } = [];
        public List<(Guid Customer, SavedInvoiceTemplate Template)> Saved { get; } = [];
        public Task<IReadOnlyList<SavedInvoiceTemplate>> SavedTemplatesAsync(Guid customerId, string provider, string environment, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<SavedInvoiceTemplate>>(Saved.Where(x => x.Customer == customerId && x.Template.Provider == provider && x.Template.Environment == environment).Select(x => x.Template).ToList());
        public Task SaveTemplateAsync(Guid customerId, string provider, string environment, string pattern, string series, Guid actor, bool makeDefault = false, CancellationToken ct = default)
        {
            bool Same(SavedInvoiceTemplate t) => t.Provider == provider && t.Environment == environment;
            if (!Saved.Any(x => x.Customer == customerId && Same(x.Template) && x.Template.Pattern == pattern && x.Template.Series == series))
                Saved.Add((customerId, new(Guid.NewGuid(), provider, environment, pattern, series, DateTime.UtcNow)));
            if (makeDefault)
                for (var i = 0; i < Saved.Count; i++)
                    if (Saved[i].Customer == customerId && Same(Saved[i].Template))
                        Saved[i] = (customerId, Saved[i].Template with { IsDefault = Saved[i].Template.Pattern == pattern && Saved[i].Template.Series == series });
            return Task.CompletedTask;
        }
        public List<(Guid Customer, InvoiceConnection Connection)> Connections { get; } = [];
        public Task<IReadOnlyList<InvoiceConnection>> ConnectionsAsync(Guid customerId, string provider, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<InvoiceConnection>>(Connections.Where(x => x.Customer == customerId && x.Connection.Provider == provider).Select(x => x.Connection).ToList());
        public Task SaveConnectionAsync(Guid customerId, InvoiceConnection connection, Guid actor, CancellationToken ct = default)
        {
            Connections.RemoveAll(x => x.Customer == customerId && x.Connection.Provider == connection.Provider && x.Connection.Environment == connection.Environment);
            Connections.Add((customerId, connection));
            return Task.CompletedTask;
        }
        public Task DeleteConnectionAsync(Guid customerId, string provider, string environment, CancellationToken ct = default)
        {
            Connections.RemoveAll(x => x.Customer == customerId && x.Connection.Provider == provider && x.Connection.Environment == environment);
            return Task.CompletedTask;
        }
        public Task DeleteTemplateAsync(Guid customerId, Guid templateId, CancellationToken ct = default)
        {
            Saved.RemoveAll(x => x.Customer == customerId && x.Template.Id == templateId);
            return Task.CompletedTask;
        }
        public Dictionary<Guid, DateTime> PaidAt { get; } = [];
        public Dictionary<Guid, DateTime> NextAttempt { get; } = [];
        private readonly Dictionary<Guid, int> attempts = [];

        public Order Order(Guid id) => Payments.Orders.Single(o => o.Order.Id == id).Order;
        public void Update(Guid id, Func<Order, Order> change)
        {
            var i = Payments.Orders.FindIndex(o => o.Order.Id == id);
            Payments.Orders[i] = (Payments.Orders[i].Customer, change(Payments.Orders[i].Order));
        }

        public Task<CustomerInvoiceSettings> SettingsAsync(Guid customerId, CancellationToken ct = default) =>
            Task.FromResult(Settings.TryGetValue(customerId, out var s) ? s : CustomerInvoiceSettings.Empty(customerId));
        public Task SaveSettingsAsync(CustomerInvoiceSettings settings, Guid actor, CancellationToken ct = default) { Settings[settings.CustomerId] = settings; return Task.CompletedTask; }

        public Task<IReadOnlyList<(Guid CustomerId, Guid OrderId)>> DueAsync(int max, DateTime utcNow, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<(Guid, Guid)>>(Payments.Orders.Where(x => Settings.TryGetValue(x.Customer, out var s) && s.IsReady
                    && x.Order.Status == OrderStatus.Paid && x.Order.AutoIssueInvoice && (x.Order.InvoiceStatus is OrderInvoiceStatus.None or OrderInvoiceStatus.Pending || PayInvoiceView.IsPreview(x.Order))
                    && (x.Order.InvoiceIssueMode is not null || s.AutoIssueEnabled && s.AutoIssueFrom is { } from && PaidAt.GetValueOrDefault(x.Order.Id, utcNow) >= from)
                    && (!NextAttempt.TryGetValue(x.Order.Id, out var next) || next <= utcNow))
                .Take(max).Select(x => (x.Customer, x.Order.Id)).ToList());

        public Task<OrderInvoiceJob?> ClaimAsync(Guid customerId, Guid orderId, DateTime utcNow, DateTime leaseUntil, bool manual, CancellationToken ct = default)
        {
            var row = Payments.Orders.FirstOrDefault(x => x.Customer == customerId && x.Order.Id == orderId);
            var o = row.Order;
            if (o is null || o.Status != OrderStatus.Paid || !(o.InvoiceStatus is OrderInvoiceStatus.None or OrderInvoiceStatus.Pending || manual && o.InvoiceStatus is OrderInvoiceStatus.Failed or OrderInvoiceStatus.Draft || PayInvoiceView.IsPreview(o)))
                return Task.FromResult<OrderInvoiceJob?>(null);
            attempts[orderId] = manual ? 1 : attempts.GetValueOrDefault(orderId) + 1;
            var code = o.InvoiceCode ?? OrderInvoiceRules.InvoiceCode(o.OrderNo, orderId);
            Update(orderId, x => x with { InvoiceStatus = OrderInvoiceStatus.Pending, InvoiceCode = code, InvoiceBuyerCheck = PayInvoiceView.IsPreview(o) ? null : x.InvoiceBuyerCheck });
            return Task.FromResult<OrderInvoiceJob?>(Job(customerId, o, code));
        }

        public Task<OrderInvoiceJob?> PreviewClaimAsync(Guid customerId, Guid orderId, DateTime utcNow, DateTime leaseUntil, CancellationToken ct = default)
        {
            var o = Payments.Orders.FirstOrDefault(x => x.Customer == customerId && x.Order.Id == orderId).Order;
            if (o is null || !PayInvoiceView.CanPreview(o)) return Task.FromResult<OrderInvoiceJob?>(null);
            var code = o.InvoiceCode ?? OrderInvoiceRules.InvoiceCode(o.OrderNo, orderId);
            Update(orderId, x => x with { InvoiceCode = code });
            return Task.FromResult<OrderInvoiceJob?>(Job(customerId, o, code));
        }
        public Task PreviewSavedAsync(Guid customerId, Guid orderId, string invoiceCode, CancellationToken ct = default)
        {
            Update(orderId, o => o with { InvoiceStatus = OrderInvoiceStatus.Draft, InvoiceBuyerCheck = InvoiceBuyerChecks.Preview, InvoiceBuyerCheckAt = DateTime.UtcNow, InvoiceError = null });
            return Task.CompletedTask;
        }

        private OrderInvoiceJob Job(Guid customerId, Order o, string code)
        {
            var orderId = o.Id;
            var b = o.ContactId is Guid c ? Payments.Contacts.First(x => x.Contact.Id == c).Contact : null;
            return new(customerId, orderId, o.OrderNo, o.Description, code, attempts.GetValueOrDefault(orderId),
                Payments.Merchants.TryGetValue(customerId, out var m) ? m : null, b?.Type, b?.Name, b?.LegalName, b?.TaxCode, b?.Address, b?.Phone, b?.Email,
                o.Lines.Select(l => new OrderInvoiceLine(l.LineNumber, l.ItemName, l.UnitName, l.Quantity, l.UnitPrice, l.TaxRateCode, l.AmountBeforeTax, l.TaxAmount)).ToList(),
                o.InvoiceStatus == OrderInvoiceStatus.Draft, o.InvoiceIssueMode, PayInvoiceView.IsPreview(o));
        }

        public Task CompleteAsync(Guid customerId, Guid orderId, OrderInvoiceIssued issued, string? note, CancellationToken ct = default)
        {
            Update(orderId, o => o with { InvoiceStatus = OrderInvoiceStatus.Issued, InvoiceNumber = issued.InvoiceNumber ?? o.InvoiceNumber, InvoiceIssuedAt = o.InvoiceIssuedAt ?? DateTime.UtcNow, InvoiceError = note });
            NextAttempt.Remove(orderId);
            return Task.CompletedTask;
        }
        public Task<bool> DraftRemovedAsync(Guid customerId, Guid orderId, string newInvoiceCode, CancellationToken ct = default)
        {
            if (Payments.Orders.FirstOrDefault(x => x.Customer == customerId && x.Order.Id == orderId).Order is not { InvoiceStatus: OrderInvoiceStatus.Draft }) return Task.FromResult(false);
            Update(orderId, o => o with { InvoiceStatus = OrderInvoiceStatus.None, InvoiceCode = newInvoiceCode, AutoIssueInvoice = PayInvoiceView.IsPreview(o) && o.AutoIssueInvoice, InvoiceIssueMode = PayInvoiceView.IsPreview(o) ? o.InvoiceIssueMode : null, InvoiceError = null, InvoiceBuyerCheck = null, InvoiceBuyerCheckAt = null });
            NextAttempt.Remove(orderId);
            return Task.FromResult(true);
        }

        // INVOICE-DRAFT-CONFIRM: the buyer's check of a draft made on purpose, as dbo.CustomerOrders keeps it.
        public List<Guid> DraftAnnouncementsForgotten { get; } = [];
        public Task AwaitBuyerCheckAsync(Guid customerId, Guid orderId, CancellationToken ct = default)
        {
            if (Order(orderId).InvoiceStatus != OrderInvoiceStatus.Draft) return Task.CompletedTask;
            Update(orderId, o => o with { InvoiceBuyerCheck = InvoiceBuyerChecks.Waiting, InvoiceBuyerCheckAt = DateTime.UtcNow, InvoiceBuyerNote = null });
            DraftAnnouncementsForgotten.Add(orderId);
            return Task.CompletedTask;
        }

        public Task<bool> BuyerCheckAsync(Guid customerId, Guid orderId, bool confirmed, string? note, CancellationToken ct = default)
        {
            if (Payments.Orders.FirstOrDefault(x => x.Customer == customerId && x.Order.Id == orderId).Order is not
                { InvoiceStatus: OrderInvoiceStatus.Draft, InvoiceBuyerCheck: InvoiceBuyerChecks.Waiting or InvoiceBuyerChecks.Disputed }) return Task.FromResult(false);
            Update(orderId, o => o with { InvoiceBuyerCheck = confirmed ? InvoiceBuyerChecks.Confirmed : InvoiceBuyerChecks.Disputed, InvoiceBuyerCheckAt = DateTime.UtcNow,
                InvoiceBuyerNote = confirmed ? null : note });
            return Task.FromResult(true);
        }

        public Task<IReadOnlyList<(Guid CustomerId, Guid OrderId)>> BuyerCheckOverdueAsync(DateTime beforeUtc, int max, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<(Guid, Guid)>>(Payments.Orders
                .Where(x => x.Order is { InvoiceStatus: OrderInvoiceStatus.Draft, InvoiceBuyerCheck: InvoiceBuyerChecks.Waiting } && x.Order.InvoiceBuyerCheckAt < beforeUtc)
                .OrderBy(x => x.Order.InvoiceBuyerCheckAt).Take(max).Select(x => (x.Customer, x.Order.Id)).ToList());

        public Task<bool> BuyerCheckExpiredAsync(Guid customerId, Guid orderId, CancellationToken ct = default)
        {
            if (Payments.Orders.FirstOrDefault(x => x.Customer == customerId && x.Order.Id == orderId).Order is not
                { InvoiceStatus: OrderInvoiceStatus.Draft, InvoiceBuyerCheck: InvoiceBuyerChecks.Waiting }) return Task.FromResult(false);
            Update(orderId, o => o with { InvoiceBuyerCheck = InvoiceBuyerChecks.Expired, InvoiceBuyerCheckAt = DateTime.UtcNow });
            return Task.FromResult(true);
        }

        public Task DraftAsync(Guid customerId, Guid orderId, string note, CancellationToken ct = default)
        {
            Update(orderId, o => o with { InvoiceStatus = OrderInvoiceStatus.Draft, InvoiceError = note });
            NextAttempt.Remove(orderId);
            return Task.CompletedTask;
        }
        public Task RetryLaterAsync(Guid customerId, Guid orderId, DateTime nextAttemptAt, string error, CancellationToken ct = default)
        {
            Update(orderId, o => o with { InvoiceError = error });
            NextAttempt[orderId] = nextAttemptAt;
            return Task.CompletedTask;
        }
        public Task FailAsync(Guid customerId, Guid orderId, string error, CancellationToken ct = default)
        {
            Update(orderId, o => o with { InvoiceStatus = OrderInvoiceStatus.Failed, InvoiceError = error });
            return Task.CompletedTask;
        }
        public Task MarkEmailedAsync(Guid customerId, Guid orderId, CancellationToken ct = default)
        {
            Update(orderId, o => o with { InvoiceEmailedAt = DateTime.UtcNow });
            return Task.CompletedTask;
        }
        public Task<InvoiceSigningHealth> SigningHealthAsync(Guid customerId, CancellationToken ct = default)
        {
            var orders = Payments.Orders.Where(x => x.Customer == customerId).Select(x => x.Order).ToList();
            var issued = orders.Where(o => o.InvoiceStatus == OrderInvoiceStatus.Issued).Max(o => o.InvoiceIssuedAt);
            var failed = orders.Any(o => o.InvoiceStatus == OrderInvoiceStatus.Draft && o.InvoiceError?.StartsWith(OrderInvoiceRules.SigningFailedPrefix, StringComparison.Ordinal) == true)
                ? DateTime.UtcNow : (DateTime?)null;
            return Task.FromResult(new InvoiceSigningHealth(issued, failed));
        }
    }

    public sealed class FakeInvoiceApi : ITingeeInvoiceApi
    {
        public bool IsConfigured { get; set; } = true;
        public List<TingeeInvoiceAccountRequest> Saved { get; } = [];
        public List<TingeeInvoiceRequest> Issued { get; } = [];
        public List<TingeeInvoiceRequest> Drafts { get; } = [];
        public List<string> Emails { get; } = [];
        public List<string> Downloads { get; } = [];
        public List<long> Deleted { get; } = [];
        public Queue<Exception> IssueErrors { get; } = new();
        public Queue<Exception> DraftErrors { get; } = new();

        public Task<IReadOnlyList<TingeeInvoiceProvider>> GetProvidersAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<TingeeInvoiceProvider>>([]);
        public Task<TingeePage<TingeeInvoiceAccount>> GetAccountsAsync(long merchantId, CancellationToken ct = default) => Task.FromResult(new TingeePage<TingeeInvoiceAccount>());
        public Task<long> SaveAccountAsync(TingeeInvoiceAccountRequest request, CancellationToken ct = default) { Saved.Add(request); return Task.FromResult(78L); }
        public Task DeleteAccountAsync(long merchantId, long accountId, CancellationToken ct = default) { Deleted.Add(accountId); return Task.CompletedTask; }
        public Task<IReadOnlyList<TingeeInvoiceTemplate>> GetTemplatesAsync(long merchantId, long? accountId, int? invoiceNoToCheck = null, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<TingeeInvoiceTemplate>>([new() { InvoicePattern = "1", InvoiceSeries = "C26TAB" }]);
        public Task<TingeeInvoicePdf> CreateDraftAsync(TingeeInvoiceRequest request, CancellationToken ct = default)
        {
            Drafts.Add(request);
            if (DraftErrors.TryDequeue(out var error)) return Task.FromException<TingeeInvoicePdf>(error);
            return Task.FromResult(new TingeeInvoicePdf { InvoiceCode = request.InvoiceCode, PdfBase64 = "JVBERi0xLjQK" });
        }
        public Task<TingeeIssuedInvoice> CreateAndIssueAsync(TingeeInvoiceRequest request, CancellationToken ct = default)
        {
            Issued.Add(request);
            return IssueErrors.TryDequeue(out var error) ? Task.FromException<TingeeIssuedInvoice>(error)
                : Task.FromResult(new TingeeIssuedInvoice { InvoiceCode = request.InvoiceCode, InvoiceNumber = "0000123", ReservationCode = "LOOKUP1" });
        }
        public Task<TingeeInvoicePdf> DownloadAsync(long merchantId, string invoiceCode, long? accountId = null, CancellationToken ct = default)
        {
            Downloads.Add(invoiceCode);
            return Task.FromResult(new TingeeInvoicePdf { InvoiceCode = invoiceCode, PdfBase64 = "JVBERi0xLjQK" });
        }
        public Task SendEmailAsync(long merchantId, string invoiceCode, string recipientEmail, string? buyerName = null, long? accountId = null, CancellationToken ct = default)
        {
            Emails.Add(recipientEmail);
            return Task.CompletedTask;
        }
    }
}
