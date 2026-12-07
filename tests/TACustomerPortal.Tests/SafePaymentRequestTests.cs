using System.IO.Compression;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TACustomerPortal.Web.Services;
using TAPortal.Shared;
using TAPortal.Integrations.Tingee;
using Xunit;
using static TACustomerPortal.Tests.SafeCustomerPaymentsTests;

namespace TACustomerPortal.Tests;

// SERVICE-PACKAGES phase 7 (operator 2026-12-03: "Làm luôn phần 7"): payment request templates — library, custom upload with
// analysis, approval, plan limit, printing from an order / a collection and from the public payment link.
public sealed class SafePaymentRequestTests
{
    private const string Payload = "00020101021238570010A000000727012700069704220113VQRQABCD11020208QRIBFTTA53037045406150000";
    private static readonly PaymentRequestSeller Seller = new("Công ty Bán Hàng", "0100000001", "1 Láng Hạ, Hà Nội", "0900000001", "ban@hang.vn");

    private static Order OpenOrder(Guid? contact = null) =>
        new(Guid.NewGuid(), "DH261203-0001", contact, "Khách lẻ", null, "Tiệc cuối năm", 150_000, 50_000, OrderStatus.Partial, TingeeQrTypes.Static,
            Payload, "123456789", null, 1440, DateTime.UtcNow.AddHours(2), true, OrderInvoiceStatus.None, null, DateTime.UtcNow,
            [OrderMath.Line(1, "Set tiệc", "suất", 1, 150_000, "0")]);

    private static PaymentRequestTemplate Library(string code = "CHUAN") => PaymentRequestTemplate.BuiltIn with { Id = Guid.NewGuid(), LibraryCode = code };

    // Operator 2026-12-07: "Bổ sung số tài khoản gốc, số tài khoản hiện tại là số tài khoản VA".
    [Theory]
    [InlineData("CHUAN")]
    [InlineData("HIEN-DAI")]
    [InlineData("GON")]
    public void EveryLibraryTemplateShowsTheBankAccountAndTheVaApart(string code)
    {
        var bank = new BankAccount(Guid.NewGuid(), "970422", "MBB", "MB Bank", "business-account", "000111222888", "CONG TY TNHH A", "VQRQABCD1102", false, null,
            BankStatus.Active, null, null, null, null, true, DateTime.UtcNow);
        var data = PaymentRequestData.FromOrder(OpenOrder() with { QrAccount = "VQRQABCD1102" }, OrderStatus.Partial, null, bank, Seller, null, null);
        Assert.Equal("000111222888", data.AccountNumber);
        Assert.Equal("VQRQABCD1102", data.VaAccount);
        var html = PaymentRequestRenderer.Render(Library(code), data);
        Assert.Contains("000111222888", html);
        Assert.Contains("VQRQABCD1102", html);
        Assert.DoesNotContain("{{", html);

        // A QR paying straight into the account number: one line, no VA.
        var plain = PaymentRequestData.FromOrder(OpenOrder() with { QrAccount = "000111222888" }, OrderStatus.Partial, null, bank with { VaAccountNumber = null, IsNotifyAccountNumber = true }, Seller, null, null);
        Assert.Equal("000111222888", plain.AccountNumber);
        Assert.Null(plain.VaAccount);
        Assert.DoesNotContain("Số tài khoản VA", PaymentRequestRenderer.Render(Library(code), plain));
    }

    [Theory]
    [InlineData("CHUAN")]
    [InlineData("HIEN-DAI")]
    [InlineData("GON")]
    public void EveryLibraryTemplateShowsTheAmountWordsTransferAndQr(string code)
    {
        var data = PaymentRequestData.FromOrder(OpenOrder(), OrderStatus.Partial, null, null, Seller, null, "https://app.hoadontudong.vn/pay/abc");
        var html = PaymentRequestRenderer.Render(Library(code), data);
        Assert.Contains("100.000 ₫", html);                              // what is still due, not the total
        Assert.Contains("Một trăm nghìn đồng", html);
        Assert.Contains("DH2612030001", html);                            // transfer content as matched by the bank feed
        Assert.Contains("data-prq-qr", html);
        Assert.Contains("<svg", html);
        Assert.Contains("Công ty Bán Hàng", html);
        Assert.DoesNotContain("{{", html);
        Assert.DoesNotContain("}}", html);
    }

    [Fact]
    public void ValuesAreEncodedEmptyLinesHiddenAndAClosedOrderHasNoQr()
    {
        var contact = Contact(Guid.NewGuid(), "KH1", "<script>alert(1)</script>");
        var paid = OpenOrder(contact.Id) with { PaidAmount = 150_000, Status = OrderStatus.Paid };
        var html = PaymentRequestRenderer.Render(Library(), PaymentRequestData.FromOrder(paid, OrderStatus.Paid, contact, null, Seller, null, null));
        Assert.DoesNotContain("<script>alert", html);
        Assert.Contains("&lt;script&gt;", html);
        Assert.DoesNotContain("Mã số thuế: <", html.Replace("Mã số thuế: 0100000001", ""));   // buyer without a tax code: no empty line
        Assert.DoesNotContain("Hạn thanh toán", html);                     // no open QR, no deadline
        Assert.Contains("data-prq-qr-none", html);
        Assert.Contains("Đã thanh toán đủ", html);
    }

    [Fact]
    public void ACollectionListsItsOrders()
    {
        var c = new Collection(Guid.NewGuid(), "PT261203-0001", null, "Công ty Mua", null, null, 300_000, 0, PaymentCollectionStatus.Awaiting, TingeeQrTypes.Static, Payload,
            null, null, 1440, DateTime.UtcNow.AddHours(1), null, DateTime.UtcNow, null,
            [new(Guid.NewGuid(), "DH1", 1, 100_000, 100_000, 0, OrderStatus.Awaiting, null, DateTime.UtcNow, 0), new(Guid.NewGuid(), "DH2", 2, 200_000, 200_000, 0, OrderStatus.Awaiting, "Tháng 11", DateTime.UtcNow, 0)], 2);
        var html = PaymentRequestRenderer.Render(Library(), PaymentRequestData.FromCollection(c, PaymentCollectionStatus.Awaiting, null, null, Seller, null, null));
        Assert.Contains("Đơn DH1", html);
        Assert.Contains("Đơn DH2", html);
        Assert.Contains("Tháng 11", html);
        Assert.Contains("300.000 ₫", html);
        Assert.Contains("data-prq-qr", html);
    }

    [Fact]
    public void UploadedHtmlIsSanitised()
    {
        var clean = PaymentRequestSanitizer.Clean("<p style=\"color:red\" onclick=\"x()\">{{TenKhachHang}}</p><script>alert(1)</script><img src=\"https://tracker.example/x.png\">"
            + "<img src=\"data:image/png;base64,iVBORw0KGgo=\"><a href=\"javascript:alert(1)\">x</a><iframe src=\"https://x\"></iframe><form><input></form>");
        Assert.Contains("color:", clean);
        Assert.Contains("{{TenKhachHang}}", clean);
        Assert.DoesNotContain("onclick", clean);
        Assert.DoesNotContain("<script", clean);
        Assert.DoesNotContain("tracker.example", clean);
        Assert.Contains("data:image/png;base64", clean);
        Assert.DoesNotContain("javascript:", clean);
        Assert.DoesNotContain("<iframe", clean);
        Assert.DoesNotContain("<input", clean);
    }

    [Fact]
    public void ApprovalNeedsTheAmountAndTheQrAndKnownFields()
    {
        Assert.Equal(2, PaymentRequestRules.Problems("<p>{{TenKhachHang}}</p>").Count);
        Assert.Contains(PaymentRequestRules.Problems("<p>{{SoTien}} {{QR}} {{TenSai}}</p>"), p => p.Contains("{{TenSai}}"));
        Assert.Empty(PaymentRequestRules.Problems("<p>{{SoTien}}</p>{{#MaSoThue}}<p>{{MaSoThue}}</p>{{/MaSoThue}}<div>{{QR}}</div>"));
    }

    [Fact]
    public void SectionsShowOnlyWithAValue()
    {
        var v = new Dictionary<string, string> { ["MaSoThue"] = "", ["DiaChi"] = "Hà Nội" };
        Assert.Equal("[][Địa chỉ: Hà Nội]", PaymentRequestRenderer.Fill("[{{#MaSoThue}}MST: {{MaSoThue}}{{/MaSoThue}}][{{#DiaChi}}Địa chỉ: {{DiaChi}}{{/DiaChi}}]", v));
        Assert.Equal("x", PaymentRequestRenderer.Fill("x{{KhongCo}}", v));
    }

    [Fact]
    public void AFileWithPlaceholdersNeedsNoAnalysisAndGetsAQr()
    {
        var direct = PaymentRequestPrompt.Direct("<p>Kính gửi {{TenKhachHang}}, số tiền {{SoTien}}</p>")!;
        Assert.Contains("{{QR}}", direct.Html);
        Assert.Null(direct.Model);
        Assert.Null(PaymentRequestPrompt.Direct("<p>Kính gửi ông A</p>"));
    }

    [Fact]
    public void PicturesStayOutOfThePromptAndComeBack()
    {
        var (stripped, images) = PaymentRequestPrompt.StripImages("<img src=\"data:image/png;base64,AAAA\"><p>x</p><img src=\"data:image/jpeg;base64,BBBB\">");
        Assert.Equal(2, images.Count);
        Assert.DoesNotContain("base64", stripped);
        var json = "{\"html\":\"<img src=\\\"prq-img:1\\\"><p>{{SoTien}}</p>\",\"found\":[{\"field\":\"{{SoTien}}\",\"original\":\"1.000.000\"},{\"field\":\"Bịa\",\"original\":\"x\"}],\"note\":\"Đã nhận ra số tiền.\"}";
        var parsed = PaymentRequestPrompt.Parse(json, images, "claude-opus-5-5", 1000, 2000, 0.044m);
        Assert.Contains("data:image/jpeg;base64,BBBB", parsed.Html);
        Assert.Single(parsed.Found);
        Assert.Equal("SoTien", parsed.Found[0].Field);
        Assert.Equal("Đã nhận ra số tiền.", parsed.Note);
    }

    [Fact]
    public void ThePromptListsEveryField()
    {
        foreach (var f in PaymentRequestFields.All) Assert.Contains("{{" + f.Key + "}}", PaymentRequestPrompt.System);
        Assert.Contains("{{QR}}", PaymentRequestPrompt.System);
    }

    [Fact]
    public void WordAndExcelFormsAreReadAsHtml()
    {
        var docx = PaymentRequestFiles.ToHtml(".docx", Docx("<w:p><w:pPr><w:jc w:val=\"center\"/></w:pPr><w:r><w:rPr><w:b/></w:rPr><w:t>PHIẾU ĐỀ NGHỊ</w:t></w:r></w:p>"
            + "<w:tbl><w:tr><w:tc><w:p><w:r><w:t>Kính gửi:</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>{{TenKhachHang}}</w:t></w:r></w:p></w:tc></w:tr></w:tbl>"))!;
        Assert.Contains("text-align:center", docx);
        Assert.Contains("font-weight:bold", docx);
        Assert.Contains("PHIẾU ĐỀ NGHỊ", docx);
        Assert.Contains("<table", docx);
        Assert.Contains("{{TenKhachHang}}", docx);
        var xlsx = PaymentRequestFiles.ToHtml(".xlsx", Xlsx())!;
        Assert.Contains("Số tiền", xlsx);
        Assert.Contains("1500000", xlsx);
        Assert.Null(PaymentRequestFiles.ToHtml(".pdf", Encoding.ASCII.GetBytes("%PDF-1.4 test")));
        Assert.Throws<PaymentRequestFiles.FileException>(() => PaymentRequestFiles.ToHtml(".docx", [1, 2, 3]));
        Assert.Throws<PaymentRequestFiles.FileException>(() => PaymentRequestFiles.ToHtml(".pdf", [1, 2, 3, 4, 5, 6]));
    }

    [Fact]
    public void ThePlanLimitsCustomTemplatesAndAnalysesAreCapped()
    {
        Assert.Equal(0, PaymentRequestRules.CustomLimit(null, false));
        Assert.Equal(3, PaymentRequestRules.CustomLimit(new ServicePlanTier(null, 1, 1, 3, 3, true, false, null), false));
        Assert.Equal(int.MaxValue, PaymentRequestRules.CustomLimit(null, true));
        var quota = new PaymentRequestAnalysisQuota(TimeProvider.System);
        var account = Guid.NewGuid();
        for (var i = 0; i < PaymentRequestRules.MaxAnalysesPerDay; i++) Assert.True(quota.TryTake(account));
        Assert.False(quota.TryTake(account));
        Assert.True(quota.TryTake(Guid.NewGuid()));
    }

    // ---------- pages ----------

    [Fact]
    public async Task AnOwnerUploadsAFormApprovesItAndPrintsAnOrderWithIt()
    {
        var packages = new MemoryServicePackageStore(TimeProvider.System);
        var plan = packages.Add("TIEU-CHUAN", ServicePackageTypes.Transaction, 0, 2000, 999_000, 365);
        packages.Packages[^1] = plan = plan with { Plan = new ServicePlanTier(null, 2, 2, 3, 1, true, false, 600) };
        await packages.ConfirmPaidAsync(packages.AddPurchase(A, plan).Id, 999_000, "CASH", null, UserId);
        var templates = new MemoryTemplateStore();
        var ai = new FakeAnalyzer();
        using var f = With(Factory("OWNER", out var store, out _, packages), templates, ai);
        var c = Client(f);

        var index = WebUtility.HtmlDecode(await c.GetStringAsync("/paymentrequests"));
        Assert.Contains("data-prq-library-item=\"CHUAN\"", index);
        Assert.Contains("0 / 1", index);
        var token = await Token(c, "/paymentrequests");
        var upload = await c.PostAsync("/paymentrequests/upload", Form(token, "mau.docx",
            Docx("<w:p><w:r><w:t>Kính gửi: Công ty ABC — Số tiền: 1.000.000 đ</w:t></w:r></w:p>")));
        Assert.Equal(HttpStatusCode.Redirect, upload.StatusCode);
        var t = Assert.Single(templates.Rows);
        Assert.Equal(PaymentRequestStatus.Draft, t.Template.Status);
        Assert.Equal(1, ai.Calls);
        Assert.Contains("Kính gửi: <b>{{TenKhachHang}}</b>", t.Template.Html);
        Assert.Contains("onclick", ai.LastAnswer);                       // the model's answer had a handler…
        Assert.DoesNotContain("onclick", t.Template.Html);               // …which never reaches the template

        // The plan allows one custom template: a second upload is refused before reading the file.
        var second = await c.PostAsync("/paymentrequests/upload", Form(token, "mau2.docx", Docx("<w:p><w:r><w:t>x</w:t></w:r></w:p>")));
        Assert.Equal(HttpStatusCode.Redirect, second.StatusCode);
        Assert.Single(templates.Rows);
        Assert.Equal(1, ai.Calls);

        var edit = WebUtility.HtmlDecode(await c.GetStringAsync($"/paymentrequests/edit/{t.Template.Id}"));
        Assert.Contains("data-prq-approve", edit);
        Assert.Contains("sandbox=\"\"", edit);
        var approve = await Post(c, $"/paymentrequests/edit/{t.Template.Id}", await Token(c, $"/paymentrequests/edit/{t.Template.Id}"),
            new() { ["Name"] = "Mẫu kế toán", ["Html"] = t.Template.Html!, ["ShowLines"] = "true", ["approve"] = "true" });
        Assert.Equal(HttpStatusCode.Redirect, approve.StatusCode);
        Assert.Equal(PaymentRequestStatus.Ready, templates.Rows[0].Template.Status);
        Assert.True(templates.Rows[0].Template.IsDefault);                // the first usable template becomes the default

        var order = OpenOrder();
        store.Orders.Add((A, order));
        var print = WebUtility.HtmlDecode(await c.GetStringAsync($"/paymentrequests/order/{order.Id}"));
        Assert.Contains("Kính gửi: <b>Khách lẻ</b>", print);
        Assert.Contains("data-prq-qr", print);
        Assert.Contains("data-prq-print", print);
        Assert.Contains("100.000 ₫", print);
    }

    [Fact]
    public async Task AnApprovalWithoutTheQrIsRefused()
    {
        var templates = new MemoryTemplateStore();
        var id = await templates.CreateAsync(A, PaymentRequestTemplate.BuiltIn with { Kind = PaymentRequestKinds.Custom, LibraryCode = null, Name = "Mẫu", Html = "<p>{{SoTien}}</p>",
            Status = PaymentRequestStatus.Draft, IsDefault = false }, null, null, UserId);
        using var f = With(Factory("OWNER", out _, out _), templates, new FakeAnalyzer());
        var c = Client(f);
        var r = await Post(c, $"/paymentrequests/edit/{id}", await Token(c, $"/paymentrequests/edit/{id}"),
            new() { ["Name"] = "Mẫu", ["Html"] = "<p>{{SoTien}}</p>", ["approve"] = "true" });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Contains("{{QR}}", WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));
        Assert.Equal(PaymentRequestStatus.Draft, templates.Rows[0].Template.Status);
    }

    [Fact]
    public async Task StaffPrintButCannotManageTemplates()
    {
        using var f = With(Factory("STAFF", out var store, out _), new MemoryTemplateStore(), new FakeAnalyzer());
        var c = Client(f);
        var order = OpenOrder();
        store.Orders.Add((A, order));
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/paymentrequests/order/{order.Id}")).StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, (await c.GetAsync($"/paymentrequests/edit/{Guid.NewGuid()}")).StatusCode);
        var index = WebUtility.HtmlDecode(await c.GetStringAsync("/paymentrequests"));
        Assert.DoesNotContain("asp-action=\"UseLibrary\"", index);
        Assert.DoesNotContain("data-prq-upload-form", index);
    }

    [Fact]
    public async Task TheBuyerOpensThePaymentRequestFromThePaymentLinkEvenBeforeTheMigration()
    {
        // No template store replaced: the SQL store fails (tests never reach SQL) and the built-in template is used.
        using var f = Factory("MEMBER", out var store, out _);
        var pages = f.Services.GetRequiredService<MemoryOrderPageStore>();
        var order = OpenOrder();
        store.Orders.Add((A, order));
        var token = await pages.TokenAsync(A, order.Id);
        var c = Client(f);
        var pay = WebUtility.HtmlDecode(await c.GetStringAsync("/pay/" + token));
        Assert.Contains($"href=\"/pay/{token}/phieu\"", pay);
        var html = WebUtility.HtmlDecode(await c.GetStringAsync($"/pay/{token}/phieu"));
        Assert.Contains("PHIẾU ĐỀ NGHỊ THANH TOÁN", html);
        Assert.Contains("data-prq-qr", html);
        Assert.Contains("DH2612030001", html);
        Assert.DoesNotContain("data-prq-choice", html);                    // the buyer does not choose templates
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/pay/xxxxxxxxxxxxxxxxxxxxxxxxx/phieu")).StatusCode);
    }

    // ---------- helpers ----------

    private static WebApplicationFactory<Program> With(WebApplicationFactory<Program> f, MemoryTemplateStore templates, FakeAnalyzer ai) =>
        f.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        {
            s.RemoveAll<IPaymentRequestTemplateStore>();
            s.AddSingleton<IPaymentRequestTemplateStore>(templates);
            s.RemoveAll<IPaymentRequestAnalyzer>();   // never the Claude API from a test
            s.AddSingleton<IPaymentRequestAnalyzer>(ai);
        }));

    private static MultipartFormDataContent Form(string token, string fileName, byte[] bytes)
    {
        var body = new MultipartFormDataContent { { new StringContent(token), "__RequestVerificationToken" }, { new StringContent("Mẫu kế toán"), "name" } };
        body.Add(new ByteArrayContent(bytes), "file", fileName);
        return body;
    }

    internal static byte[] Docx(string bodyXml)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            using var w = new StreamWriter(zip.CreateEntry("word/document.xml").Open());
            w.Write("<?xml version=\"1.0\" encoding=\"UTF-8\"?><w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\" "
                + "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><w:body>" + bodyXml + "</w:body></w:document>");
        }
        return ms.ToArray();
    }

    private static byte[] Xlsx()
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            void Put(string path, string xml) { using var w = new StreamWriter(zip.CreateEntry(path).Open()); w.Write(xml); }
            const string s = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            Put("xl/workbook.xml", $"<workbook xmlns=\"{s}\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"A\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
            Put("xl/_rels/workbook.xml.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"x\" Target=\"worksheets/sheet1.xml\"/></Relationships>");
            Put("xl/sharedStrings.xml", $"<sst xmlns=\"{s}\"><si><t>Số tiền</t></si></sst>");
            Put("xl/worksheets/sheet1.xml", $"<worksheet xmlns=\"{s}\"><sheetData><row r=\"1\"><c r=\"A1\" t=\"s\"><v>0</v></c><c r=\"C1\"><v>1500000</v></c></row></sheetData></worksheet>");
        }
        return ms.ToArray();
    }

    /// <summary>Answers like the model would, including a handler the sanitiser must remove.</summary>
    internal sealed class FakeAnalyzer : IPaymentRequestAnalyzer
    {
        public int Calls { get; private set; }
        public string LastAnswer { get; private set; } = "";
        public bool IsConfigured => true;
        public Task<PaymentRequestAnalysis> AnalyzeAsync(string? html, byte[]? pdf, CancellationToken cancellationToken)
        {
            Calls++;
            LastAnswer = "<p onclick=\"steal()\">Kính gửi: <b>{{TenKhachHang}}</b> — Số tiền: {{SoTien}}</p><div>{{QR}}</div>";
            return Task.FromResult(new PaymentRequestAnalysis(LastAnswer, [new("TenKhachHang", "Công ty ABC"), new("SoTien", "1.000.000 đ")],
                "Đã nhận ra tên khách hàng và số tiền; mã QR đặt dưới số tiền.", "claude-opus-5-5", 3000, 1500, 0.042m));
        }
    }

    internal sealed class MemoryTemplateStore : IPaymentRequestTemplateStore
    {
        public List<(Guid Customer, PaymentRequestTemplate Template, byte[]? File)> Rows { get; } = [];

        public Task<IReadOnlyList<PaymentRequestTemplate>> TemplatesAsync(Guid customerId) =>
            Task.FromResult<IReadOnlyList<PaymentRequestTemplate>>(Rows.Where(r => r.Customer == customerId).Select(r => r.Template).ToList());
        public Task<PaymentRequestTemplate?> TemplateAsync(Guid customerId, Guid id) => Task.FromResult<PaymentRequestTemplate?>(Rows.FirstOrDefault(r => r.Customer == customerId && r.Template.Id == id).Template);
        public Task<int> CustomCountAsync(Guid accountId) => Task.FromResult(Rows.Count(r => r.Template.IsCustom));
        public Task<Guid> CreateAsync(Guid customerId, PaymentRequestTemplate t, byte[]? file, string? type, Guid actor)
        {
            var id = Guid.NewGuid();
            var isDefault = t.Status == PaymentRequestStatus.Ready && !Rows.Any(r => r.Customer == customerId && r.Template.IsDefault);
            Rows.Add((customerId, t with { Id = id, IsDefault = isDefault, CreatedAt = DateTime.UtcNow }, file));
            return Task.FromResult(id);
        }
        public Task<bool> UpdateAsync(Guid customerId, PaymentRequestTemplate t, Guid actor)
        {
            var i = Rows.FindIndex(r => r.Customer == customerId && r.Template.Id == t.Id);
            if (i < 0) return Task.FromResult(false);
            // As the SQL store: approving a template while none is the default makes it the default.
            var isDefault = t.Status == PaymentRequestStatus.Ready && (t.IsDefault || !Rows.Any(r => r.Customer == customerId && r.Template.IsDefault));
            Rows[i] = (customerId, t with { IsDefault = isDefault }, Rows[i].File);
            return Task.FromResult(true);
        }
        public Task<bool> SetDefaultAsync(Guid customerId, Guid id, Guid actor)
        {
            for (var i = 0; i < Rows.Count; i++) if (Rows[i].Customer == customerId) Rows[i] = (customerId, Rows[i].Template with { IsDefault = Rows[i].Template.Id == id }, Rows[i].File);
            return Task.FromResult(true);
        }
        public Task<bool> DeleteAsync(Guid customerId, Guid id, Guid actor) => Task.FromResult(Rows.RemoveAll(r => r.Customer == customerId && r.Template.Id == id) == 1);
        public Task<(string FileName, string ContentType, byte[] Data)?> SourceAsync(Guid customerId, Guid id) =>
            Task.FromResult(Rows.FirstOrDefault(r => r.Customer == customerId && r.Template.Id == id) is { File: { } f, Template: var t } ? (t.SourceFileName ?? "f", "application/octet-stream", f) : ((string, string, byte[])?)null);
        public Task<PaymentRequestSeller?> SellerAsync(Guid customerId) => Task.FromResult<PaymentRequestSeller?>(Seller);
    }
}
