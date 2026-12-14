using TAPortal.Integrations.Notifications;
using System.Text.RegularExpressions;
using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using TACustomerPortal.Web.Services;
using TAPortal.Integrations.Tingee;
using TAPortal.Integrations.ZaloMiniApp;
using static TACustomerPortal.Tests.SafeCustomerEInvoiceTests;
using static TACustomerPortal.Tests.SafeCustomerPaymentsTests;

namespace TACustomerPortal.Tests;

// SELLER-CONSENT-OTP (operator 2026-12-14): the seller's important authorisations are confirmed by a Zalo OTP sent to the
// signed-in user's own phone, and recorded with the document version, its text hash, the phone and the time. No SQL: the memory
// store follows SqlSellerConsentStore (latest row per document).
public sealed class SafeSellerConsentTests
{
    internal sealed class MemoryConsentStore : ISellerConsentStore
    {
        /// <summary>Every company has confirmed every current document (the default of the other web tests).</summary>
        public bool AllConfirmed;
        public readonly List<SellerConsent> Rows = [];

        public Task<IReadOnlyList<SellerConsent>> LatestAsync(Guid customerId, CancellationToken ct = default)
        {
            if (AllConfirmed)
                return Task.FromResult<IReadOnlyList<SellerConsent>>(SellerConsentDocs.All.Select(d =>
                    new SellerConsent(customerId, UserId, d.Kind, d.Version, d.Sha256, "84912345678", Guid.NewGuid(), DateTime.UtcNow, null, null, "Thành viên")).ToList());
            return Task.FromResult<IReadOnlyList<SellerConsent>>(Rows.Where(r => r.CustomerId == customerId).GroupBy(r => r.Kind)
                .Select(g => g.OrderByDescending(r => r.ConfirmedAtUtc).First()).ToList());
        }

        public Task AddAsync(IReadOnlyList<SellerConsent> consents, CancellationToken ct = default)
        {
            Rows.AddRange(consents);
            return Task.CompletedTask;
        }
    }

    private static readonly Guid Company = Guid.Parse("c0000000-0000-0000-0000-00000000000c");

    internal sealed class MemoryNotice : ISellerConsentNotice
    {
        public readonly List<(string Phone, string? Person, string? Company, string? TaxCode, DateTime At)> Sent = [];
        public string? Fail;
        public Task<string?> SendAsync(string phone, string? personName, string? companyName, string? taxCode, DateTime confirmedAtUtc, CancellationToken ct = default)
        {
            Sent.Add((phone, personName, companyName, taxCode, confirmedAtUtc));
            return Task.FromResult(Fail);
        }
    }

    private static (SafeZaloMiniAppTests.Rig Rig, MemoryConsentStore Store, SellerConsents Consents) Setup() => Setup(new MemoryNotice());

    private static (SafeZaloMiniAppTests.Rig Rig, MemoryConsentStore Store, SellerConsents Consents) Setup(MemoryNotice notice)
    {
        var rig = new SafeZaloMiniAppTests.Rig();
        var store = new MemoryConsentStore();
        return (rig, store, new SellerConsents(store, rig.Otp, rig.Clock, NullLogger<SellerConsents>.Instance, [notice]));
    }

    // Operator 2026-12-14: once the last of the three documents is confirmed, one ZNS "Hoàn tất xác nhận pháp lý" goes to the
    // phone that received the code; a failed message never undoes the confirmation.
    [Fact]
    public async Task ConfirmingTheLastDocumentSendsTheDoneMessageOnce()
    {
        var notice = new MemoryNotice { Fail = "Template chưa được duyệt" };
        var (rig, store, consents) = Setup(notice);
        async Task<string?> Confirm(params string[] kinds)
        {
            rig.Clock.Now += PhoneVerification.MinInterval;
            var sent = await consents.SendAsync(SafeZaloMiniAppTests.Ann, null);
            Assert.True(sent.Ok, sent.Error);
            return await consents.ConfirmAsync(Company, SafeZaloMiniAppTests.Ann, kinds, sent.ChallengeId!.Value, rig.Sender.Sent[^1].Data["otp"], null, null,
                default, "Công ty A", "0312345678");
        }
        Assert.Null(await Confirm(SellerConsentKinds.EInvoice, SellerConsentKinds.DataProcessing));
        Assert.Empty(notice.Sent);
        Assert.Null(await Confirm(SellerConsentKinds.BankLink));   // the message fails: the confirmation still stands
        var (phone, _, company, tax, at) = Assert.Single(notice.Sent);
        Assert.Equal(("84912345678", "Công ty A", "0312345678"), (phone, company, tax));
        Assert.Equal(rig.Clock.GetUtcNow().UtcDateTime, at);
        Assert.Equal(3, (await consents.CurrentAsync(Company)).Count);
        Assert.Null(await Confirm(SellerConsentKinds.BankLink));   // confirming again later sends nothing
        Assert.Single(notice.Sent);

        var data = ConsentDoneZns.Data("Nguyễn Văn An", "Công ty A", "0312345678", new DateTime(2026, 12, 14, 2, 30, 0, DateTimeKind.Utc));
        Assert.Equal("Đã xác nhận pháp lý thành công", data["status"]);
        Assert.Equal("09:30:00 14/12/2026", data["confirmed_time"]);
        Assert.Equal(["customer_name", "shop_name", "tax_code", "status", "confirmed_time"], data.Keys);
        Assert.Equal("Quý khách", ConsentDoneZns.Data(null, null, null, DateTime.UtcNow)["customer_name"]);
    }

    [Fact]
    public void EachStepNeedsItsDocumentsAndTheDataAgreement()
    {
        Assert.Equal(3, SellerConsentDocs.All.Select(d => d.Kind).Distinct().Count());
        Assert.All(SellerConsentDocs.All, d => Assert.Matches("^[0-9a-f]{64}$", d.Sha256));
        Assert.NotEqual(SellerConsentDocs.EInvoice.Sha256, (SellerConsentDocs.EInvoice with { Text = SellerConsentDocs.EInvoice.Text + "." }).Sha256);
        Assert.Equal([SellerConsentKinds.EInvoice, SellerConsentKinds.DataProcessing], SellerConsentDocs.For(SellerConsentKinds.EInvoice));
        Assert.Equal([SellerConsentKinds.BankLink, SellerConsentKinds.DataProcessing], SellerConsentDocs.For(SellerConsentKinds.BankLink));
        // The authorisation says what the platform is not, and that an unanswered draft is signed after the deadline.
        Assert.Contains("không phải tổ chức nhận ủy nhiệm lập hóa đơn", SellerConsentDocs.EInvoice.Text);
        Assert.Contains($"quá {InvoiceBuyerChecks.Deadline.TotalDays:00} ngày", SellerConsentDocs.EInvoice.Text);
        Assert.Contains("không nhận, không giữ, không chi hộ tiền", SellerConsentDocs.BankLink.Text);
    }

    [Fact]
    public async Task OneZaloCodeConfirmsTheTickedDocumentsAndKeepsWhoWhenAndWhichText()
    {
        var (rig, store, consents) = Setup();
        Assert.Equal(2, (await consents.MissingAsync(Company, SellerConsentKinds.EInvoice)).Count);
        var sent = await consents.SendAsync(SafeZaloMiniAppTests.Ann, "1.2.3.4");
        Assert.True(sent.Ok, sent.Error);
        var (phone, _, data) = Assert.Single(rig.Sender.Sent);
        Assert.Equal("84912345678", phone);
        var kinds = new[] { SellerConsentKinds.EInvoice, SellerConsentKinds.DataProcessing };

        var wrong = data["otp"] == "000000" ? "111111" : "000000";
        Assert.StartsWith("Mã không đúng", await consents.ConfirmAsync(Company, SafeZaloMiniAppTests.Ann, kinds, sent.ChallengeId!.Value, wrong, null, null));
        Assert.Empty(store.Rows);   // a wrong code records nothing

        Assert.Null(await consents.ConfirmAsync(Company, SafeZaloMiniAppTests.Ann, kinds, sent.ChallengeId!.Value, data["otp"], "1.2.3.4", "Test browser"));
        Assert.Equal(2, store.Rows.Count);
        Assert.All(store.Rows, r =>
        {
            Assert.Equal((Company, SafeZaloMiniAppTests.Ann, "84912345678", sent.ChallengeId!.Value, SellerConsentDocs.Version), (r.CustomerId, r.UserId, r.Phone, r.ChallengeId, r.Version));
            Assert.Equal(rig.Clock.GetUtcNow().UtcDateTime, r.ConfirmedAtUtc);   // the moment the right code was entered
            Assert.Equal(SellerConsentDocs.Get(r.Kind)!.Sha256, r.TextSha256);
            Assert.Equal(("1.2.3.4", "Test browser"), (r.Ip, r.UserAgent));
            Assert.Equal("…678", r.MaskedPhone);
        });
        Assert.Empty(await consents.MissingAsync(Company, SellerConsentKinds.EInvoice));
        Assert.Equal([SellerConsentKinds.BankLink], (await consents.MissingAsync(Company, SellerConsentKinds.BankLink)).Select(d => d.Kind));

        // A code works once.
        Assert.NotNull(await consents.ConfirmAsync(Company, SafeZaloMiniAppTests.Ann, [SellerConsentKinds.BankLink], sent.ChallengeId!.Value, data["otp"], null, null));
        Assert.Equal(2, store.Rows.Count);
    }

    [Fact]
    public async Task APhoneCodeNeverConfirmsADocumentAndAConsentCodeNeverVerifiesThePhone()
    {
        var (rig, store, consents) = Setup();
        var phoneCode = await rig.Otp.RequestAsync(SafeZaloMiniAppTests.Ann, null);
        Assert.NotNull(await consents.ConfirmAsync(Company, SafeZaloMiniAppTests.Ann, [SellerConsentKinds.EInvoice], phoneCode.ChallengeId!.Value, rig.Sender.Sent[^1].Data["otp"], null, null));
        Assert.Empty(store.Rows);

        rig.Clock.Now += PhoneVerification.MinInterval;
        var consentCode = await consents.SendAsync(SafeZaloMiniAppTests.Ann, null);
        Assert.NotNull(await rig.Otp.VerifyAsync(SafeZaloMiniAppTests.Ann, consentCode.ChallengeId!.Value, rig.Sender.Sent[^1].Data["otp"]));
        Assert.False(await rig.Otp.IsVerifiedAsync(SafeZaloMiniAppTests.Ann));
        Assert.Equal(PhoneVerification.ConsentPurpose, rig.Store.Otps[^1].Purpose);
    }

    [Fact]
    public async Task AnOlderVersionOrAnotherTextMustBeConfirmedAgain()
    {
        var (_, store, consents) = Setup();
        var d = SellerConsentDocs.DataProcessing;
        store.Rows.Add(new(Company, UserId, d.Kind, "2026-01-01", d.Sha256, "84912345678", Guid.NewGuid(), DateTime.UtcNow, null, null));
        store.Rows.Add(new(Company, UserId, SellerConsentKinds.BankLink, SellerConsentDocs.Version, new string('0', 64), "84912345678", Guid.NewGuid(), DateTime.UtcNow, null, null));
        Assert.Equal([SellerConsentKinds.BankLink, SellerConsentKinds.DataProcessing], (await consents.MissingAsync(Company, SellerConsentKinds.BankLink)).Select(x => x.Kind));
        Assert.Empty(await consents.CurrentAsync(Company));
    }

    [Fact]
    public async Task TurningOnAutomaticInvoicesOrLinkingABankWaitsForTheConfirmation()
    {
        var invoices = new MemoryInvoiceStore();
        var consentStore = new MemoryConsentStore();
        using var f = Factory("OWNER", out var payments, out _, invoiceStore: invoices, invoiceApi: new FakeInvoiceApi(), consents: consentStore);
        payments.Merchants[A] = 9001;
        invoices.Settings[A] = Ready(A) with { AutoIssueEnabled = false, AutoIssueFrom = null };
        var c = Client(f);
        var page = WebUtility.HtmlDecode(await c.GetStringAsync("/einvoice"));
        Assert.Contains("data-cp-consent-needed", page);
        Assert.Contains("Ủy quyền kết nối và ký số hóa đơn điện tử", page);

        var token = await Token(c, "/einvoice");
        var r = await Post(c, "/einvoice/save", token, new() { ["Template.Pattern"] = "1", ["Template.Series"] = "C26TAA", ["Template.IssueMode"] = "SIGNED" });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.StartsWith("/consents?need=EINVOICE_AUTH", r.Headers.Location!.OriginalString);
        Assert.False(invoices.Settings[A].AutoIssueEnabled);   // nothing changed
        // Turning automatic invoices off never needs it.
        Assert.Equal(HttpStatusCode.Redirect, (await Post(c, "/einvoice/save", token, new() { ["Template.Pattern"] = "1", ["Template.Series"] = "C26TAA", ["Template.IssueMode"] = "NONE" })).StatusCode);
        Assert.Equal("/EInvoice", (await Post(c, "/einvoice/save", token, new() { ["Template.Pattern"] = "1", ["Template.Series"] = "C26TAA", ["Template.IssueMode"] = "NONE" })).Headers.Location!.OriginalString);

        var bank = await c.GetAsync("/banks/add");
        Assert.Equal(HttpStatusCode.Redirect, bank.StatusCode);
        Assert.StartsWith("/consents?need=BANK_LINK", bank.Headers.Location!.OriginalString);

        // The consent page ticks what the step needs and asks for a Zalo code.
        var consentsPage = WebUtility.HtmlDecode(await c.GetStringAsync(bank.Headers.Location!.OriginalString));
        Assert.Contains("value=\"BANK_LINK\" checked", consentsPage);
        Assert.Contains("value=\"DATA_PROCESSING\" checked", consentsPage);
        Assert.Contains("value=\"EINVOICE_AUTH\" />", consentsPage);
        Assert.Contains("Gửi mã xác nhận qua Zalo", consentsPage);
        Assert.Contains("thay mặt Công ty A", consentsPage);
        // Operator 2026-12-14: one tab per document, red until confirmed; the bank tab is the one opened.
        Assert.Equal(3, Regex.Matches(consentsPage, "data-cp-consent-state=\"missing\"").Count);
        Assert.Matches("aria-selected=\"true\"\\s+class=\"cp-consent-tab is-missing\" data-cp-consent-tab=\"BANK_LINK\"", consentsPage);
        Assert.Contains("data-cp-consent-count=\"0\"", consentsPage);
        // The overview lists the confirmations as the first setup step.
        var overview = WebUtility.HtmlDecode(await c.GetStringAsync("/"));
        Assert.Contains("data-cp-setup-step=\"legal\" data-cp-setup-state=\"next\"", overview);
        Assert.True(overview.IndexOf("data-cp-setup-step=\"legal\"") < overview.IndexOf("data-cp-setup-step=\"company\""));

        // Once confirmed, the same save goes through.
        foreach (var doc in SellerConsentDocs.All)
            consentStore.Rows.Add(new(A, UserId, doc.Kind, doc.Version, doc.Sha256, "84912345678", Guid.NewGuid(), DateTime.UtcNow, null, null, "Thành viên"));
        r = await Post(c, "/einvoice/save", token, new() { ["Template.Pattern"] = "1", ["Template.Series"] = "C26TAA", ["Template.IssueMode"] = "SIGNED" });
        Assert.Equal("/EInvoice", r.Headers.Location!.OriginalString);
        Assert.True(invoices.Settings[A].AutoIssueEnabled);
        var done = WebUtility.HtmlDecode(await c.GetStringAsync("/consents"));
        Assert.Contains("data-cp-consent-done", done);
        Assert.DoesNotContain("data-cp-consent-missing", done);
        Assert.Contains("bởi <strong>Thành viên</strong>, mã OTP Zalo gửi tới số …678", done);
        Assert.Equal(3, Regex.Matches(done, "data-cp-consent-state=\"done\"").Count);
        Assert.Contains("Đã hoàn thành cả 3 xác nhận.", done);
        Assert.DoesNotContain("data-cp-setup-step=\"legal\" data-cp-setup-state=\"next\"", WebUtility.HtmlDecode(await c.GetStringAsync("/")));
    }

    [Fact]
    public async Task OnlyOwnersAndAdminsConfirmAndTickingSomethingComesFirst()
    {
        using (var f = Factory("MEMBER", out _, out _, consents: new MemoryConsentStore()))
        {
            var c = Client(f);
            var page = WebUtility.HtmlDecode(await c.GetStringAsync("/consents"));
            Assert.Contains("Chỉ chủ sở hữu hoặc quản trị viên", page);
            Assert.DoesNotContain("Gửi mã xác nhận qua Zalo", page);
            var token = await Token(c, "/consents");
            Assert.Equal(HttpStatusCode.Forbidden, (await Post(c, "/consents/send", token, new() { ["kinds"] = SellerConsentKinds.BankLink })).StatusCode);
        }
        using (var f = Factory("OWNER", out _, out _, consents: new MemoryConsentStore()))
        {
            var c = Client(f);
            var token = await Token(c, "/consents");
            var r = await Post(c, "/consents/send", token, new() { ["returnUrl"] = "https://evil.example/" });
            Assert.Equal("/consents", r.Headers.Location!.OriginalString);   // nothing ticked; never back to another site
            Assert.Contains("Tôi đã đọc và đồng ý", WebUtility.HtmlDecode(await c.GetStringAsync("/consents")));
        }
    }
}
