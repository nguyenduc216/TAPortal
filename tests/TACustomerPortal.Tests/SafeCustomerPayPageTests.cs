using System.Net;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using TACustomerPortal.Web.Services;
using TAPortal.Shared;
using TAPortal.Integrations.Branding;
using TAPortal.Integrations.Tingee;
using static TACustomerPortal.Tests.SafeCustomerPaymentsTests;

namespace TACustomerPortal.Tests;

// Logos (company and its customers) and the public payment page of an order (/pay/{token}). No SQL: the in-memory store
// below follows SqlOrderPageStore's rules (tokens per order, invoice details frozen once the invoice is issued or cancelled).
public sealed class SafeCustomerPayPageTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D, 0x49, 0x48, 0x44, 0x52];

    [Fact]
    public void LogosAreRecognisedByContentAndSvgIsRefused()
    {
        Assert.Equal("image/png", LogoUpload.Sniff(Png));
        Assert.Equal("image/jpeg", LogoUpload.Sniff([0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10]));
        Assert.Equal("image/webp", LogoUpload.Sniff("RIFF\0\0\0\0WEBPVP8 "u8));
        Assert.Null(LogoUpload.Sniff("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>"u8));
        Assert.Null(LogoUpload.Sniff([]));
        Assert.Matches("^[A-Za-z0-9_-]{32}$", SqlOrderPageStore.NewToken());
        Assert.NotEqual(SqlOrderPageStore.NewToken(), SqlOrderPageStore.NewToken());
        Assert.Equal("BM", TACustomerPortal.Web.Models.PayPageVm.Initials("Công ty TNHH Bình Minh"));
        Assert.Equal("A", TACustomerPortal.Web.Models.PayPageVm.Initials("Công ty A"));
        Assert.Equal("?", TACustomerPortal.Web.Models.PayPageVm.Initials(" "));
    }

    [Fact]
    public async Task ThePaymentPageShowsBothPartiesTheOrderTheQrAndACountdown()
    {
        using var f = Factory("MEMBER", out var store, out _);
        var pages = f.Services.GetRequiredService<MemoryOrderPageStore>();
        var contact = new Contact(Guid.NewGuid(), "KH001", "Nhà hàng Sen", "Công ty TNHH Sen Việt", "0109876543", null, null, null, null, true, BuyerTypes.Business);
        store.Contacts.Add((A, contact));
        var order = OpenOrder(contact.Id);
        store.Orders.Add((A, order));
        pages.Logos[(A, contact.Id)] = new LogoImage("image/png", Png, DateTime.UtcNow);
        var c = Client(f);

        // The order page gives the link; members (not only managers) can see and share it.
        var details = WebUtility.HtmlDecode(await c.GetStringAsync($"/orders/details/{order.Id}"));
        Assert.Contains("data-cp-order-history", details);                     // operator 2026-12-02: the folded order history
        var link = Regex.Match(details, "href=\"(https://app.hoadontudong.vn/pay/[A-Za-z0-9_-]{32})[?]v=[a-f0-9]{10}\"[^>]*>.*?Xem link QR", RegexOptions.Singleline).Groups[1].Value;   // ?v= follows the QR (2026-12-01)
        Assert.NotEmpty(link);
        Assert.Equal(link, Regex.Match(await c.GetStringAsync($"/orders/details/{order.Id}"), "https://app.hoadontudong.vn/pay/[A-Za-z0-9_-]{32}").Value);   // stable

        // Operator 2026-11-30: the QR as a picture to send the customer (Zalo reads a QR from a picture, not from a link).
        Assert.Contains("data-cp-qr-share", details);
        Assert.Contains("data-cp-qr-copy", details);
        Assert.Contains("data-cp-qr-download", details);
        // The QR frame styles only the QR itself, not the button icons under it (operator 2026-11-30: icons blew up).
        var css = await c.GetStringAsync("/css/customer.css");
        Assert.Contains(".cp-qr > svg {", css);
        Assert.DoesNotContain(".cp-qr svg {", css);
        Assert.Contains($"data-cp-qr-link=\"{link}/qr.png\"", details);
        Assert.Contains("\"Nội dung chuyển khoản\",\"DH2611060001\"", Regex.Unescape(details));
        Assert.Contains("\"seller\":\"Công ty A\",\"buyer\":\"Nhà hàng Sen\"", Regex.Unescape(details));   // "Kính gửi" on the picture
        var png = await c.GetAsync(link + "/qr.png");
        Assert.Equal(HttpStatusCode.OK, png.StatusCode);
        Assert.Equal("image/png", png.Content.Headers.ContentType?.MediaType);
        Assert.Null(png.Content.Headers.ContentDisposition);                 // opens as a picture, not a download
        var picture = await png.Content.ReadAsByteArrayAsync();
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, picture[..4]);
        // The full picture, not the bare QR: seller, "Kính gửi", amount and transfer details under the QR make it tall.
        using (var bitmap = SkiaSharp.SKBitmap.Decode(picture)) { Assert.Equal(1440, bitmap.Width); Assert.True(bitmap.Height > bitmap.Width * 1.3); }

        var page = WebUtility.HtmlDecode(await c.GetStringAsync(link));
        Assert.Contains("Công ty A", page);                                   // seller
        Assert.Contains("Nhà hàng Sen", page);                                // their customer
        Assert.Contains("class=\"cp-pay__bridge\"", page);                    // the two logos are joined
        // Operator 2026-11-06: customer on the left, seller on the right, a bank in between (the money's path).
        var buyerAt = page.IndexOf("cp-pay__party--buyer", StringComparison.Ordinal);
        var bridgeAt = page.IndexOf("class=\"cp-pay__bridge\"", StringComparison.Ordinal);
        Assert.True(buyerAt >= 0 && buyerAt < bridgeAt && bridgeAt < page.IndexOf("cp-pay__party--seller", StringComparison.Ordinal));
        Assert.Contains("M5 6l7 -3l7 3", page[bridgeAt..page.IndexOf("cp-pay__party--seller", StringComparison.Ordinal)]);   // building-bank icon
        var i = store.Orders.FindIndex(x => x.Order.Id == order.Id);
        store.Orders[i] = (A, store.Orders[i].Order with { Status = OrderStatus.Paid, PaidAmount = 150_000 });
        var paid = System.Net.WebUtility.HtmlDecode(await c.GetStringAsync(link));
        // Paid: the picture says so instead of carrying a code (operator 2026-12-01).
        var paidPicture = await c.GetAsync(link + "/qr.png");
        Assert.Equal("image/png", paidPicture.Content.Headers.ContentType?.MediaType);
        using (var bitmap = SkiaSharp.SKBitmap.Decode(await paidPicture.Content.ReadAsByteArrayAsync())) Assert.Equal((1200, 630), (bitmap.Width, bitmap.Height));
        Assert.Contains("class=\"cp-pay__bridge is-paid\"", paid);            // paid: a green check instead of the bank
        Assert.Contains("Đơn hàng đã được thanh toán đủ.<br />Cảm ơn quý khách!", paid);   // operator 2026-11-17: two lines on a phone
        store.Orders[i] = (A, store.Orders[i].Order with { Status = OrderStatus.Awaiting, PaidAmount = 0 });
        Assert.Contains(new Uri(link).AbsolutePath + "/logo/buyer?v=", page);                 // buyer logo uploaded, seller shows initials
        Assert.DoesNotContain("/logo/seller", page);
        Assert.Contains("Tiệc cuối năm", page);                               // title = description
        Assert.Contains("<dd>0109876543</dd>", page);                         // invoice details of the buyer, as recorded
        Assert.Contains("<dd>Công ty TNHH Sen Việt</dd>", page);
        Assert.Contains("<svg", page);
        Assert.Contains("150.000 ₫", page);
        // Operator 2026-11-17: the name on its own line, then "qty unit × unit price" and the amount (nowrap, for billions).
        Assert.Contains("<span class=\"cp-pay__line-name\">Set tiệc</span><span class=\"cp-pay__line-row\"><small class=\"cp-muted\">1 suất × 150.000 ₫</small><strong>150.000 ₫</strong>", System.Net.WebUtility.HtmlDecode(page));
        Assert.Contains("DH2611060001", page);                               // transfer content
        // Link previews (operator 2026-11-30): seller first in the title, then the transfer content and the customer.
        // Operator 2026-12-01: the preview is the order's QR card (Zalo offers "Chuyển khoản" on it), versioned with the QR.
        Assert.Matches("<meta property=\"og:image\" content=\"https://app.hoadontudong.vn/pay/[A-Za-z0-9_-]{32}/card.png[?]v=[a-f0-9]{10}\"", page);
        var card = await c.GetAsync(link + "/card.png");
        using (var bitmap = SkiaSharp.SKBitmap.Decode(await card.Content.ReadAsByteArrayAsync())) Assert.Equal((1200, 630), (bitmap.Width, bitmap.Height));
        Assert.Contains("<meta property=\"og:title\" content=\"Công ty A · Tiệc cuối năm\"", page);
        Assert.Contains("<meta property=\"og:description\" content=\"Nội dung chuyển khoản: DH2611060001 · Khách hàng: Nhà hàng Sen · QR hết hạn lúc ", page);
        // "Chuyển khoản" (twice) opens a banking app with the QR's own transfer, like tapping a QR in Zalo.
        Assert.Equal(2, Regex.Matches(page, "data-cp-open-dialog=\"bankApps\"").Count);
        Assert.Contains("href=\"https://dl.vietqr.io/pay?app=mb&amp;ba=", await c.GetStringAsync(link));
        Assert.Contains("&url=https%3A%2F%2Fapp.hoadontudong.vn%2Fpay%2F", page);               // back to this page after paying
        // "Tải ảnh mã QR" (under the QR and among the banks that only open the app) with the details drawn under the QR.
        Assert.Equal(2, Regex.Matches(page, "data-cp-save-qr>").Count);
        Assert.Contains("\"file\":\"QR-DH261106-0001.png\"", page);
        // Operator 2026-11-10: a stray brace once printed "} else {" and the "no QR" message under an open QR.
        Assert.DoesNotMatch(@">\s*\}\s*else\s*\{", page);
        Assert.DoesNotContain("cp-pay__done", page);
        // Copy buttons for banks that cannot fill the transfer in: account, amount (digits only), content.
        Assert.Contains("data-cp-copy-text=\"123456789\"", page);
        Assert.Contains("data-cp-copy-text=\"150000\"", page);
        Assert.Contains("data-cp-copy-text=\"DH2611060001\"", page);
        // The buyer's tax code was recorded by the seller: shown, not editable by the payer.
        Assert.DoesNotContain("cp-pay__save", page);
        Assert.Contains("Thông tin xuất hóa đơn do người bán cung cấp.", page);
        // A forged post (token taken from a walk-in order's page, which has the form) is refused by the server too.
        var walkIn = OpenOrder(null);
        store.Orders.Add((A, walkIn));
        var form = await Token(c, "/pay/" + await pages.TokenAsync(A, walkIn.Id));
        var refused = await Post(c, new Uri(link).AbsolutePath + "/invoice", form, new() { ["TaxCode"] = "0309999999" });
        Assert.Equal(HttpStatusCode.Redirect, refused.StatusCode);
        Assert.Null((await pages.InvoiceBuyerAsync(A, order.Id)).TaxCode);
        Assert.Matches("data-cp-countdown=\"[0-9T:.-]+", page);
        Assert.Contains("data-cp-poll=\"" + new Uri(link).AbsolutePath + "/status\"", page);
        Assert.False(PartnerText.Mentions(Regex.Replace(page, "<script.*?</script>|<link[^>]*>", "", RegexOptions.Singleline)));
        Assert.DoesNotContain("cp-sidebar", page);                            // its own shell, no portal navigation
        var title = page.IndexOf("id=\"payTitle\"", StringComparison.Ordinal);
        var lines = page.IndexOf("cp-pay__lines", StringComparison.Ordinal);
        Assert.True(title < lines && lines < page.IndexOf("data-cp-open-dialog", StringComparison.Ordinal) && lines < page.IndexOf("id=\"invoice\"", StringComparison.Ordinal));   // goods under the title

        var logo = await c.GetAsync(link + "/logo/buyer");
        Assert.Equal("image/png", logo.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync(link + "/logo/seller")).StatusCode);
        Assert.Contains("\"status\":\"AWAITING_PAYMENT\"", await c.GetStringAsync(link + "/status"));
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/pay/" + new string('x', 32))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/pay/" + order.Id)).StatusCode);   // the order id never opens it
    }

    // Operator 2026-11-12: MB through the payment partner pays an alias ("VQR…") that banks reject when typed or prefilled
    // ("không tìm thấy tài khoản"). The page shows the real beneficiary account and steers the payer to scanning the QR.
    [Fact]
    public async Task AnAliasQrShowsTheRealBeneficiaryAccountAndNoPrefilledTransfer()
    {
        using var f = Factory("MEMBER", out var store, out _);
        var pages = f.Services.GetRequiredService<MemoryOrderPageStore>();
        var bank = new BankAccount(Guid.NewGuid(), "970422", "MBB", "MB Bank", "business-account", "000111222888", "CONG TY TNHH A", "VQRQABCD1102", false, null,
            BankStatus.Active, null, null, null, null, true, DateTime.UtcNow);
        store.Banks.Add((A, bank));
        var order = OpenOrder(null) with { BankAccountId = bank.Id, QrAccount = "VQRQANNLO4384" };
        store.Orders.Add((A, order));
        var c = Client(f);
        var page = WebUtility.HtmlDecode(await c.GetStringAsync("/pay/" + await pages.TokenAsync(A, order.Id)));
        Assert.Contains("<dt>Tài khoản thụ hưởng</dt><dd>CONG TY TNHH A</dd>", page);
        Assert.Contains("<div data-cp-pay-root><dt>Số tài khoản</dt><dd>000111222888</dd></div>", page);
        Assert.DoesNotContain("data-cp-copy-text=\"000111222888\"", page);   // operator 2026-11-30: transfers go to the VA, only it is copied
        Assert.DoesNotContain("data-cp-copy-text=\"VQRQANNLO4384\"", page);
        Assert.Contains("data-cp-pay-qr-only", page);
        Assert.DoesNotContain("dl.vietqr.io/pay?app=mb", page);                  // no prefilled transfer to the alias
        var info = Regex.Match(page, "data-cp-qr-info>(.*?)</script>", RegexOptions.Singleline).Groups[1].Value;
        Assert.Contains("\"CONG TY TNHH A\"", info);                          // drawn under the saved QR image too
        Assert.Contains("\"000111222888\"", info);
        // Operator 2026-11-30: the VA the QR pays is listed under the root account, on the page and on the saved image.
        Assert.Contains("data-cp-pay-va", page);
        Assert.Contains($"data-cp-copy-text=\"{order.OrderNo}\"", page);   // order number and VA can be copied too
        var va = Regex.Match(page, "data-cp-pay-va><dt>Số tài khoản VA</dt><dd class=\"cp-pay__copy\"><span class=\"cp-code\">([^<]+)</span>").Groups[1].Value;
        Assert.NotEmpty(va);
        Assert.Contains($"data-cp-copy-text=\"{va}\"", page);
        var rows = Regex.Unescape(info);   // the JSON escapes Vietnamese letters (ố…)
        Assert.Contains("\"Số tài khoản VA\"", rows);
        Assert.True(rows.IndexOf("\"Số tài khoản VA\"", StringComparison.Ordinal) > rows.IndexOf("\"000111222888\"", StringComparison.Ordinal));
    }

    // Operator 2026-12-29: the picture lists what the order is for right under "Mã đơn hàng" (payment page and order page).
    [Fact]
    public async Task TheQrPictureListsTheOrderLinesUnderTheOrderNumber()
    {
        using var f = Factory("MEMBER", out var store, out _);
        var pages = f.Services.GetRequiredService<MemoryOrderPageStore>();
        var order = OpenOrder(null) with
        {
            Lines =
            [
                TACustomerPortal.Web.Services.OrderMath.Line(1, "Phí dịch vụ tư vấn kế toán", "Gói", 1, 100_000, "0"),
                TACustomerPortal.Web.Services.OrderMath.Line(2, "Chữ ký số", "tháng", 2.5m, 20_000, "0")
            ]
        };
        store.Orders.Add((A, order));
        var c = Client(f);
        var link = "/pay/" + await pages.TokenAsync(A, order.Id);
        foreach (var path in new[] { link, "/Orders/Details/" + order.Id })
        {
            var json = Regex.Match(await c.GetStringAsync(path), "data-cp-qr-info>(.*?)</script>", RegexOptions.Singleline).Groups[1].Value;
            var rows = System.Text.Json.JsonDocument.Parse(json).RootElement.GetProperty("rows").EnumerateArray().Select(r => (r[0].GetString(), r[1].GetString())).ToList();
            var at = rows.IndexOf(("Mã đơn hàng", order.OrderNo));
            Assert.True(at >= 0, path);
            Assert.Equal(("Nội dung đơn hàng", "Phí dịch vụ tư vấn kế toán\nChữ ký số × 2,5 tháng"), rows[at + 1]);
        }
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync(link + "/qr.png")).StatusCode);

        var many = order with { Lines = Enumerable.Range(1, 25).Select(i => TACustomerPortal.Web.Services.OrderMath.Line(i, "Món " + i, null, 1, 1000, "0")).ToList() };
        var items = QrPictureInfo.ItemsRow(many)[1].Split('\n');
        Assert.Equal(QrPictureInfo.MaxItems, items.Length);
        Assert.Equal("… và 6 dòng khác", items[^1]);
        Assert.Equal("", QrPictureInfo.ItemsRow(order with { Lines = [] })[1]);   // no lines: the row is left out
    }

    [Fact]
    public async Task ThePayerCorrectsInvoiceDetailsUntilTheInvoiceIsIssued()
    {
        using var f = Factory("MEMBER", out var store, out _);
        var pages = f.Services.GetRequiredService<MemoryOrderPageStore>();
        var order = OpenOrder(null);   // walk-in: no buyer profile
        store.Orders.Add((A, order));
        var token = await pages.TokenAsync(A, order.Id);
        var c = Client(f);
        var page = WebUtility.HtmlDecode(await c.GetStringAsync($"/pay/{token}"));
        Assert.Contains("is-single", page);                                   // seller alone
        // Operator 2026-11-06: the Save button is always there; only a tax code found in the register is saved, with its name.
        Assert.Matches("<button class=\"cp-btn cp-btn--primary cp-pay__save\" type=\"submit\">", page);
        Assert.Contains("placeholder=\"Tự điền khi tra cứu mã số thuế\" readonly", page);

        var form = await Token(c, $"/pay/{token}");
        var bad = await Post(c, $"/pay/{token}/invoice", form, new() { ["TaxCode"] = "12", ["Name"] = "" });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Contains("Mã số thuế doanh nghiệp gồm 10 chữ số", WebUtility.HtmlDecode(await bad.Content.ReadAsStringAsync()));
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(c, $"/pay/{token}/invoice", form, new() { ["TaxCode"] = " ", ["Name"] = "Ai đó" })).StatusCode);
        var lookup = (SafeCustomerSignupTests.FakeLookup)f.Services.GetRequiredService<ITaxCodeLookup>();
        lookup.Status = TaxCodeLookupStatus.NotFound;
        var unknown = await Post(c, $"/pay/{token}/invoice", form, new() { ["TaxCode"] = "0101234567", ["Name"] = "Công ty Bình Minh" });
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Contains("Không tìm thấy mã số thuế", WebUtility.HtmlDecode(await unknown.Content.ReadAsStringAsync()));
        lookup.Status = TaxCodeLookupStatus.Unavailable;
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(c, $"/pay/{token}/invoice", form, new() { ["TaxCode"] = "0101234567", ["Name"] = "X" })).StatusCode);
        Assert.Null((await pages.InvoiceBuyerAsync(A, order.Id)).TaxCode);   // nothing saved without a register match
        lookup.Status = TaxCodeLookupStatus.Found;

        // A typed name is ignored: the registered one is saved.
        var ok = await Post(c, $"/pay/{token}/invoice", form, new() { ["TaxCode"] = " 0101 234 567 ", ["Name"] = " Công ty Bình Minh " });
        Assert.Equal(HttpStatusCode.Redirect, ok.StatusCode);
        Assert.Equal(new InvoiceBuyer("0101234567", "CÔNG TY TNHH THỬ NGHIỆM", pages.Buyers[order.Id].UpdatedAt), await pages.InvoiceBuyerAsync(A, order.Id));
        Assert.Contains("value=\"CÔNG TY TNHH THỬ NGHIỆM\"", WebUtility.HtmlDecode(await c.GetStringAsync($"/pay/{token}")));
        // The company sees what the payer entered.
        var details = WebUtility.HtmlDecode(await c.GetStringAsync($"/orders/details/{order.Id}"));
        Assert.Contains("data-cp-invoice-buyer", details);
        Assert.Contains("0101234567", details);

        // Issued: the details are shown, not editable, and a late post changes nothing.
        var i = store.Orders.FindIndex(o => o.Order.Id == order.Id);
        store.Orders[i] = (A, store.Orders[i].Order with { InvoiceStatus = OrderInvoiceStatus.Issued });
        var frozen = WebUtility.HtmlDecode(await c.GetStringAsync($"/pay/{token}"));
        Assert.DoesNotContain("data-cp-dirty-form", frozen);
        Assert.Contains("Hóa đơn điện tử đã được xuất", frozen);
        var late = await Post(c, $"/pay/{token}/invoice", form, new() { ["TaxCode"] = "0309999999", ["Name"] = "Khác" });
        Assert.Equal(HttpStatusCode.Redirect, late.StatusCode);
        Assert.Equal("0101234567", (await pages.InvoiceBuyerAsync(A, order.Id)).TaxCode);
    }

    [Fact]
    public async Task ManagersUploadTheCompanyAndCustomerLogosAndSvgIsRefused()
    {
        using var f = Factory("OWNER", out var store, out _);
        var pages = f.Services.GetRequiredService<MemoryOrderPageStore>();
        var contact = new Contact(Guid.NewGuid(), "KH001", "Chị Hoa", null, null, null, null, null, null, true);
        store.Contacts.Add((A, contact));
        var c = Client(f);

        var token = await Token(c, "/profile/company");
        Assert.Equal(HttpStatusCode.Redirect, (await Upload(c, "/profile/logo", token, "logo", "<svg/>"u8.ToArray())).StatusCode);
        Assert.False(pages.Logos.ContainsKey((A, null)));
        Assert.Equal(HttpStatusCode.Redirect, (await Upload(c, "/profile/logo", token, "logo", Png)).StatusCode);
        Assert.Equal("image/png", pages.Logos[(A, null)].ContentType);
        var company = WebUtility.HtmlDecode(await c.GetStringAsync("/profile/company"));
        Assert.Contains("/profile/companylogo?v=", company, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("image/png", (await c.GetAsync("/profile/companylogo")).Content.Headers.ContentType?.MediaType);
        Assert.Contains("data-cp-company-logo", company);                                  // sidebar shows the logo instead of initials

        var edit = await Token(c, $"/contacts/edit/{contact.Id}");
        var refused = await Upload(c, $"/contacts/edit/{contact.Id}", edit, "logo", "GIF89a"u8.ToArray(), new() { ["Code"] = "KH001", ["Name"] = "Chị Hoa" });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("PNG, JPG hoặc WEBP", WebUtility.HtmlDecode(await refused.Content.ReadAsStringAsync()));
        Assert.Equal(HttpStatusCode.Redirect, (await Upload(c, $"/contacts/edit/{contact.Id}", edit, "logo", Png, new() { ["Code"] = "KH001", ["Name"] = "Chị Hoa" })).StatusCode);
        Assert.True(pages.Logos.ContainsKey((A, contact.Id)));
        Assert.Contains($"/contacts/logo/{contact.Id}?v=", WebUtility.HtmlDecode(await c.GetStringAsync($"/contacts/edit/{contact.Id}")), StringComparison.OrdinalIgnoreCase);
        var list = WebUtility.HtmlDecode(await c.GetStringAsync("/contacts"));
        Assert.Contains($"/contacts/logo/{contact.Id}?v=", list, StringComparison.OrdinalIgnoreCase);   // logo in the customer list
        Assert.Single(Regex.Matches(list, "data-cp-contact-logo"));
        Assert.Equal(HttpStatusCode.Redirect, (await Upload(c, $"/contacts/edit/{contact.Id}", edit, null, null, new() { ["Code"] = "KH001", ["Name"] = "Chị Hoa", ["removeLogo"] = "true" })).StatusCode);
        Assert.False(pages.Logos.ContainsKey((A, contact.Id)));

        // A new customer gets its logo in the same save.
        var created = await Upload(c, "/contacts/create", await Token(c, "/contacts/create"), "logo", Png, new() { ["Code"] = "KH002", ["Name"] = "Anh Nam" });
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        Assert.True(pages.Logos.ContainsKey((A, store.Contacts.Single(x => x.Contact.Code == "KH002").Contact.Id)));
    }

    [Fact]
    public async Task MembersCannotChangeTheCompanyLogo()
    {
        using var f = Factory("MEMBER", out _, out _);
        var c = Client(f);
        var token = await Token(c, "/profile/company");
        Assert.DoesNotContain("data-cp-logo-input", await c.GetStringAsync("/profile/company"));
        Assert.Equal(HttpStatusCode.Forbidden, (await Upload(c, "/profile/logo", token, "logo", Png)).StatusCode);
        Assert.False(f.Services.GetRequiredService<MemoryOrderPageStore>().Logos.ContainsKey((A, null)));
    }

    // A dynamic VietQR of the production format: MB (970422), QR account, 54.000 đ, purpose DH2611060001.
    private const string Payload = "00020101021138570010A000000727012700069704220113VQRQANJPU31080208QRIBFTTA53037045405540005802VN62270107NPS68690812DH2611060001630478BC";

    [Fact]
    public void TheBankAppLinkCarriesExactlyTheQrsTransfer()
    {
        var t = BankAppLinks.Read(Payload)!;
        Assert.Equal(new QrTransfer("970422", "VQRQANJPU3108", 54000m, "DH2611060001"), t);
        // VietQR wants the bank code (mb), not the BIN, and a return url; without them the app opens without the transfer.
        Assert.Equal("https://dl.vietqr.io/pay?app=mb&ba=VQRQANJPU3108%40mb&am=54000&tn=DH2611060001&url=https%3A%2F%2Fpay.example%2Fpay%2Fabc",
            BankAppLinks.Link(BankAppLinks.Apps[0], t, "https://pay.example/pay/abc"));
        Assert.Equal("999999", BankAppLinks.BankCode("999999"));
        Assert.Equal(["mb", "bidv", "icb", "acb", "ocb"], BankAppLinks.Apps.Where(a => a.Autofill).Select(a => a.Id));
        Assert.Null(BankAppLinks.Read("00020101021238570010A000000727"));   // truncated
        Assert.Null(BankAppLinks.Read(null));
        Assert.Equal(BankAppLinks.Apps.Count, BankAppLinks.Apps.Select(a => a.Id).Distinct().Count());
    }

    internal sealed class FixedBankApps : IBankAppCatalog { public IReadOnlyList<BankApp> Apps => BankAppLinks.Apps; }

    private static string AppList(params (string id, string name, int fill)[] apps) =>
        System.Text.Json.JsonSerializer.Serialize(new { apps = apps.Select(a => new { appId = a.id, appName = a.name, autofill = a.fill, monthlyInstall = 1 }) });

    [Fact]
    public void TheBankAppListFollowsVietQr()
    {
        var common = Enumerable.Range(1, 9).Select(i => ($"bank{i}", $"Bank {i}", 0)).ToArray();
        var android = AppList([("vcb", "VCB Digibank", 1), ("mb", "MB Bank", 1), ("only-android", "X", 1), .. common, ("bad id", "Y", 0)]);
        var ios = AppList([("vcb", "VCB Digibank", 1), ("mb", "MB Bank", 0), .. common]);
        var apps = BankAppLinks.Merge(android, ios)!;
        Assert.Equal(new BankApp("vcb", "Vietcombank", true), apps[0]);     // autofill on both: first, known short name kept
        Assert.Equal(new BankApp("mb", "MB Bank", false), apps[1]);         // autofill on Android only: not promised
        Assert.DoesNotContain(apps, a => a.Id is "only-android" or "bad id");
        Assert.Equal(11, apps.Count);
        Assert.Null(BankAppLinks.Merge(AppList(("vcb", "VCB", 1)), AppList(("vcb", "VCB", 1))));   // too short to be real
        Assert.Null(BankAppLinks.Merge("<html>", ios));
    }

    private static Order OpenOrder(Guid? contact) =>
        new(Guid.NewGuid(), "DH261106-0001", contact, null, null, "Tiệc cuối năm", 150_000, 0, OrderStatus.Awaiting, TingeeQrTypes.Static,
            Payload, "123456789", null, 1440, DateTime.UtcNow.AddHours(2), true, OrderInvoiceStatus.None, null, DateTime.UtcNow,
            [TACustomerPortal.Web.Services.OrderMath.Line(1, "Set tiệc", "suất", 1, 150_000, "0")]);

    private static Task<HttpResponseMessage> Upload(HttpClient c, string path, string token, string? field, byte[]? bytes, Dictionary<string, string>? data = null)
    {
        var body = new MultipartFormDataContent { { new StringContent(token), "__RequestVerificationToken" } };
        foreach (var (k, v) in data ?? []) body.Add(new StringContent(v), k);
        if (field is not null && bytes is not null)
        {
            var file = new ByteArrayContent(bytes);
            file.Headers.ContentType = new MediaTypeHeaderValue("image/png");   // the declared type is ignored: content decides
            body.Add(file, field, "logo.png");
        }
        return c.PostAsync(path, body);
    }
}

/// <summary>In-memory logos and payment pages over the in-memory payment store.</summary>
public sealed class MemoryOrderPageStore(SafeCustomerPaymentsTests.MemoryPaymentStore orders) : ILogoStore, IOrderPageStore
{
    public Dictionary<(Guid Customer, Guid? Buyer), LogoImage> Logos { get; } = [];
    public Dictionary<Guid, (Guid Customer, string Token)> Tokens { get; } = [];
    public Dictionary<Guid, InvoiceBuyer> Buyers { get; } = [];

    public Task<DateTime?> LogoVersionAsync(Guid customerId, Guid? buyerId) => Task.FromResult(Logos.TryGetValue((customerId, buyerId), out var l) ? l.UpdatedAt : (DateTime?)null);
    public Task<IReadOnlyDictionary<Guid, DateTime>> BuyerLogoVersionsAsync(Guid customerId) =>
        Task.FromResult<IReadOnlyDictionary<Guid, DateTime>>(Logos.Where(l => l.Key.Customer == customerId && l.Key.Buyer is not null).ToDictionary(l => l.Key.Buyer!.Value, l => l.Value.UpdatedAt));
    public Task<LogoImage?> LogoAsync(Guid customerId, Guid? buyerId) => Task.FromResult(Logos.GetValueOrDefault((customerId, buyerId)));
    public Task SaveLogoAsync(Guid customerId, Guid? buyerId, LogoImage logo, Guid actor)
    {
        if (buyerId is null || orders.Contacts.Any(c => c.Customer == customerId && c.Contact.Id == buyerId)) Logos[(customerId, buyerId)] = logo;
        return Task.CompletedTask;
    }
    public Task RemoveLogoAsync(Guid customerId, Guid? buyerId) { Logos.Remove((customerId, buyerId)); return Task.CompletedTask; }

    public Task<string?> TokenAsync(Guid customerId, Guid orderId)
    {
        if (!orders.Orders.Any(o => o.Customer == customerId && o.Order.Id == orderId)) return Task.FromResult<string?>(null);
        if (!Tokens.TryGetValue(orderId, out var t)) Tokens[orderId] = t = (customerId, SqlOrderPageStore.NewToken());
        return Task.FromResult<string?>(t.Token);
    }

    public Task<PayPageOrder?> FindAsync(string token)
    {
        var hit = Tokens.FirstOrDefault(t => t.Value.Token == token);
        if (hit.Value.Token is null) return Task.FromResult<PayPageOrder?>(null);
        var b = Buyers.GetValueOrDefault(hit.Key);
        return Task.FromResult<PayPageOrder?>(new(hit.Value.Customer, hit.Key, hit.Value.Customer == SafeCustomerPaymentsTests.A ? "Công ty A" : "Công ty B", null, b?.TaxCode, b?.Name, b?.UpdatedAt));
    }

    public Task<InvoiceBuyer> InvoiceBuyerAsync(Guid customerId, Guid orderId) => Task.FromResult(Buyers.GetValueOrDefault(orderId) ?? new(null, null, null));

    public Task<bool> SaveInvoiceBuyerAsync(string token, string? taxCode, string? name)
    {
        var hit = Tokens.FirstOrDefault(t => t.Value.Token == token);
        var order = orders.Orders.FirstOrDefault(o => o.Order.Id == hit.Key).Order;
        if (order is null || !(order.InvoiceStatus is OrderInvoiceStatus.None or OrderInvoiceStatus.Failed || PayInvoiceView.IsPreview(order)) || order.Status is OrderStatus.Cancelled or OrderStatus.CancelledPaid)
            return Task.FromResult(false);
        Buyers[hit.Key] = new(taxCode, name, DateTime.UtcNow);
        return Task.FromResult(true);
    }
}
