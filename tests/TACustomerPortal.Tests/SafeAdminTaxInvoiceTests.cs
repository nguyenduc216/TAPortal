extern alias admin;

using System.IO.Compression;
using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using AdminModels = admin::TAPortal.Web.Models;
using AdminSecurity = admin::TAPortal.Web.Security;
using AdminServices = admin::TAPortal.Web.Services;
using Tax = admin::TAPortal.Web.Services.TaxInvoices;

namespace TACustomerPortal.Tests;

// TAX-INVOICE-DOWNLOAD: per-customer download and check of e-invoices from hoadondientu.gdt.gov.vn.
// No SQL, no network: an in-memory invoice store, a recording GDT portal fake and a fake HTTP handler for the client.
public sealed class SafeAdminTaxInvoiceTests
{
    private const string TestScheme = "SafeAdminTaxInvoice";
    private static readonly Guid Actor = Guid.Parse("71111111-2222-3333-4444-555555555555");
    private static readonly Guid A = Guid.Parse("aaaaaaaa-0000-0000-0000-0000000000b1");
    private static readonly Guid AccountId = Guid.Parse("aaaaaaaa-0000-0000-0000-0000000000b2");

    // ---- Mapping and rules --------------------------------------------------------------------------------
    [Fact]
    public void ListItemMapsToARecordInVietnamTime()
    {
        using var json = JsonDocument.Parse("""
            {"nbmst":"0101234567","nbten":"Công ty Bán","nmmst":"0309999999","nmten":"Công ty Mua","khmshdon":1,"khhdon":"C26TAA","shdon":123,
             "tdlap":"2026-10-31T17:00:00.000+0000","tgtcthue":1000000,"tgtthue":80000,"tgtttbso":1080000,"dvtte":"VND","tthai":1,"ttxly":5}
            """);
        var r = Tax.GdtInvoiceMapper.FromListItem(json.RootElement, Tax.GdtInvoiceDirection.Purchase)!;
        Assert.Equal("PURCHASE", r.Direction);
        Assert.Equal(new DateOnly(2026, 11, 1), r.InvoiceDate);          // UTC 17:00 = next day in Vietnam
        Assert.Equal(("0101234567", "1", "C26TAA", "123"), (r.SellerTaxCode, r.TemplateCode, r.Series, r.Number));
        Assert.Equal((1000000m, 80000m, 1080000m), (r.AmountBeforeTax!.Value, r.TaxAmount!.Value, r.TotalAmount!.Value));
        Assert.Equal((1, 5), (r.Status!.Value, r.ProcessStatus!.Value));
        using var missing = JsonDocument.Parse("""{"nbmst":"0101234567","khhdon":"C26TAA"}""");
        Assert.Null(Tax.GdtInvoiceMapper.FromListItem(missing.RootElement, Tax.GdtInvoiceDirection.Sold));
    }

    [Fact]
    public void PeriodsSplitByCalendarMonth()
    {
        var months = Tax.TaxInvoicePeriods.Months(new DateOnly(2026, 9, 15), new DateOnly(2026, 11, 3));
        Assert.Equal([(new DateOnly(2026, 9, 15), new DateOnly(2026, 9, 30)), (new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31)), (new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 3))], months);
    }

    [Fact]
    public void ProblemsFlagCancelledRefusedAndForeignBuyer()
    {
        Tax.TaxInvoiceRow Row(string dir, int? status, int? process, string seller, string? buyer) =>
            new(Guid.NewGuid(), dir, seller, "S", buyer, "B", "1", "C26TAA", "1", new DateOnly(2026, 11, 1), 1, 0, 1, "VND", status, process, false, null, DateTime.UtcNow);
        Assert.Empty(Tax.TaxInvoiceCheck.Problems(Row("PURCHASE", 1, 5, "0101234567", "0309999999"), "0309999999"));
        Assert.Contains("Đã bị hủy", Tax.TaxInvoiceCheck.Problems(Row("PURCHASE", 6, 5, "0101234567", "0309999999"), "0309999999"));
        Assert.Contains("CQT từ chối", Tax.TaxInvoiceCheck.Problems(Row("SOLD", 1, 2, "0309999999", null), "0309999999"));
        Assert.Contains("MST người mua khác MST khách hàng", Tax.TaxInvoiceCheck.Problems(Row("PURCHASE", 1, 5, "0101234567", "0300000001"), "0309999999"));
        Assert.Contains("MST người bán khác MST khách hàng", Tax.TaxInvoiceCheck.Problems(Row("SOLD", 1, 5, "0101234567", null), "0309999999"));
    }

    [Fact]
    public void XmlIsTakenFromTheZipOrAsIs()
    {
        var zip = new MemoryStream();
        using (var a = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var w = new StreamWriter(a.CreateEntry("details.js").Open())) w.Write("var x;");
            using (var w = new StreamWriter(a.CreateEntry("invoice.xml").Open())) w.Write("<?xml version=\"1.0\"?><HDon/>");
        }
        Assert.Equal("<?xml version=\"1.0\"?><HDon/>", Encoding.UTF8.GetString(Tax.GdtInvoicePortal.ExtractXml(zip.ToArray(), "a.xml").Content).TrimStart('﻿'));
        Assert.Equal("b.xml", Tax.GdtInvoicePortal.ExtractXml(Encoding.UTF8.GetBytes("<HDon></HDon>"), "b.xml").FileName);
        Assert.Equal(Tax.GdtFailure.NoXml, Assert.Throws<Tax.GdtPortalException>(() => Tax.GdtInvoicePortal.ExtractXml(Encoding.UTF8.GetBytes("{\"message\":\"x\"}"), "c.xml")).Kind);
    }

    // ---- HTTP client ----------------------------------------------------------------------------------------
    [Fact]
    public async Task ClientSendsTheTypedCaptchaAndReadsTheToken()
    {
        var handler = new FakeHandler(_ => Json("""{"token":"tok-1"}"""));
        var portal = Client(handler);
        Assert.Equal("tok-1", await portal.LoginAsync("0309999999", "pw", "key-1", "AB12C"));
        var sent = handler.Requests.Single();
        Assert.Equal("https://gdt.test/api/security-taxpayer/authenticate", sent.Uri);
        using var body = JsonDocument.Parse(sent.Body!);
        Assert.Equal(("0309999999", "pw", "key-1", "AB12C"), (body.RootElement.GetProperty("username").GetString(), body.RootElement.GetProperty("password").GetString(),
            body.RootElement.GetProperty("ckey").GetString(), body.RootElement.GetProperty("cvalue").GetString()));

        var wrong = Client(new FakeHandler(_ => Json("""{"message":"Mã captcha không đúng"}""", HttpStatusCode.BadRequest)));
        Assert.Equal(Tax.GdtFailure.Captcha, (await Assert.ThrowsAsync<Tax.GdtPortalException>(() => wrong.LoginAsync("u", "p", "k", "v"))).Kind);
        var denied = Client(new FakeHandler(_ => Json("""{"message":"Tên đăng nhập hoặc mật khẩu không đúng"}""", HttpStatusCode.BadRequest)));
        Assert.Equal(Tax.GdtFailure.Credentials, (await Assert.ThrowsAsync<Tax.GdtPortalException>(() => denied.LoginAsync("u", "p", "k", "v"))).Kind);
    }

    [Fact]
    public async Task ClientListsWithTheDateSearchCursorAndBearerToken()
    {
        var handler = new FakeHandler(_ => Json("""{"datas":[{"nbmst":"1"}],"total":7,"state":"abc=="}"""));
        var page = await Client(handler).ListAsync("tok-1", Tax.GdtInvoiceSource.Query, Tax.GdtInvoiceDirection.Purchase, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), "prev+state");
        Assert.Equal((1, 7, "abc=="), (page.Items.Count, page.Total, page.State));
        var sent = handler.Requests.Single();
        Assert.StartsWith("https://gdt.test/api/query/invoices/purchase?", sent.Uri);
        Assert.Contains("size=50", sent.Uri);
        Assert.Contains("search=" + Uri.EscapeDataString("tdlap=ge=01/10/2026T00:00:00;tdlap=le=31/10/2026T23:59:59"), sent.Uri);
        Assert.Contains("state=prev%2Bstate", sent.Uri);
        Assert.Equal("Bearer tok-1", sent.Authorization);

        var expired = Client(new FakeHandler(_ => Json("{}", HttpStatusCode.Unauthorized)));
        Assert.Equal(Tax.GdtFailure.SessionExpired, (await Assert.ThrowsAsync<Tax.GdtPortalException>(() =>
            expired.ListAsync("t", Tax.GdtInvoiceSource.Query, Tax.GdtInvoiceDirection.Sold, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 2), null))).Kind);
    }

    [Fact]
    public async Task CashRegisterListSendsThePageCaptchaAndReadsTheDayLimit()
    {
        var handler = new FakeHandler(_ => Json("""{"datas":[],"total":0}"""));
        await Client(handler).ListAsync("tok-1", Tax.GdtInvoiceSource.Sco, Tax.GdtInvoiceDirection.Sold, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 10), null, "k-9", " xy7 ");
        var uri = handler.Requests.Single().Uri;
        Assert.StartsWith("https://gdt.test/api/sco-query/invoices/sold?", uri);
        Assert.EndsWith("&ckey=k-9&cvalue=xy7", uri);
        await Assert.ThrowsAsync<Tax.GdtPortalException>(() => Client(handler).ListAsync("t", Tax.GdtInvoiceSource.Sco, Tax.GdtInvoiceDirection.Sold, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 2), null));

        var limited = Client(new FakeHandler(_ => Json("""{"message":"Khoảng thời gian tìm kiếm không được lớn hơn 5 ngày."}""", HttpStatusCode.BadRequest)));
        var ex = await Assert.ThrowsAsync<Tax.GdtPortalException>(() => limited.ListAsync("t", Tax.GdtInvoiceSource.Sco, Tax.GdtInvoiceDirection.Sold, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 10), null, "k", "v"));
        Assert.Equal((Tax.GdtFailure.DateRange, (int?)5), (ex.Kind, ex.MaxDays));
        var wrong = Client(new FakeHandler(_ => Json("""{"message":"Sai captcha"}""", HttpStatusCode.BadRequest)));
        Assert.Equal(Tax.GdtFailure.Captcha, (await Assert.ThrowsAsync<Tax.GdtPortalException>(() =>
            wrong.ListAsync("t", Tax.GdtInvoiceSource.Sco, Tax.GdtInvoiceDirection.Sold, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 2), null, "k", "v"))).Kind);

        var xml = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes("<HDon/>")) });
        await Client(xml).ExportXmlAsync("t", Tax.GdtInvoiceSource.Sco, new("0101234567", "1", "C26MAA", "5"));
        Assert.StartsWith("https://gdt.test/api/sco-query/invoices/export-xml?nbmst=0101234567&khhdon=C26MAA&shdon=5&khmshdon=1", xml.Requests.Single().Uri);
    }

    [Fact]
    public void CashRegisterPeriodsStayWithinTenDaysAndOneMonth()
    {
        Assert.Equal([(new DateOnly(2026, 10, 25), new DateOnly(2026, 10, 31)), (new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 10)), (new DateOnly(2026, 11, 11), new DateOnly(2026, 11, 12))],
            Tax.TaxInvoicePeriods.Chunks(new DateOnly(2026, 10, 25), new DateOnly(2026, 11, 12), 10));
        Assert.Equal(3, Tax.TaxInvoicePeriods.Chunks(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 9), 3).Count);
    }

    // ---- Excel and XML ------------------------------------------------------------------------------------
    private const string SampleXml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <HDon><DLHDon><NDHDon><DSHHDVu>
          <HHDVu><STT>1</STT><THHDVu>Giấy A4 &amp; bút</THHDVu><DVTinh>Ram</DVTinh><SLuong>2</SLuong><DGia>50000</DGia><ThTien>100000</ThTien><TSuat>8%</TSuat></HHDVu>
          <HHDVu><STT>2</STT><THHDVu>=SUM(A1)</THHDVu><SLuong>1.5</SLuong><ThTien>3000</ThTien></HHDVu>
        </DSHHDVu></NDHDon></DLHDon></HDon>
        """;

    [Fact]
    public void XmlLinesAreReadAndDtdsRefused()
    {
        var lines = Tax.TaxInvoiceXml.Lines(Encoding.UTF8.GetBytes(SampleXml.Trim()));
        Assert.Equal(2, lines.Count);
        Assert.Equal(("Giấy A4 & bút", "Ram", 2m, 50000m, 100000m, "8%"), (lines[0].Name, lines[0].Unit, lines[0].Quantity!.Value, lines[0].UnitPrice!.Value, lines[0].Amount!.Value, lines[0].VatRate));
        Assert.Equal(1.5m, lines[1].Quantity);
        var evil = """<?xml version="1.0"?><!DOCTYPE x [<!ENTITY e SYSTEM "file:///c:/windows/win.ini">]><HDon><HHDVu><THHDVu>&e;</THHDVu></HHDVu></HDon>""";
        Assert.Empty(Tax.TaxInvoiceXml.Lines(Encoding.UTF8.GetBytes(evil)));
    }

    [Fact]
    public void ExcelHasSummarySheetsWithNumbersAndGoodsLines()
    {
        var purchase = new Tax.TaxInvoiceRow(Guid.NewGuid(), "PURCHASE", "0101234567", "Nhà cung cấp", "0309999999", "Công ty Thuế", "1", "C26MAA", "12", new DateOnly(2026, 10, 3),
            100000, 8000, 108000, "VND", 6, 5, true, null, DateTime.UtcNow, "SCO");
        var sold = purchase with { Id = Guid.NewGuid(), Direction = "SOLD", SellerTaxCode = "0309999999", BuyerTaxCode = "0300000002", BuyerName = "Khách lẻ", Status = 1, Source = "QUERY" };
        var bytes = Tax.TaxInvoiceExcel.Build([purchase, sold], [(purchase, Encoding.UTF8.GetBytes(SampleXml.Trim()))], "0309999999");
        using var zip = new ZipArchive(new MemoryStream(bytes));
        string Part(string name) { using var r = new StreamReader(zip.GetEntry(name)!.Open()); return r.ReadToEnd(); }
        var workbook = Part("xl/workbook.xml");
        Assert.Contains("name=\"Mua vào\"", workbook);
        Assert.Contains("name=\"Bán ra\"", workbook);
        Assert.Contains("name=\"Chi tiết hàng hóa\"", workbook);
        var buys = Part("xl/worksheets/sheet1.xml");
        Assert.Contains("<v>100000</v>", buys);                          // amount written as a number
        Assert.Contains("Máy tính tiền", buys);
        Assert.Contains("Đã bị hủy", buys);
        Assert.Contains("Khách lẻ", Part("xl/worksheets/sheet2.xml"));
        var details = Part("xl/worksheets/sheet3.xml");
        Assert.Contains("Giấy A4 &amp; bút", details);
        Assert.Contains("=SUM(A1)", details);
        Assert.DoesNotContain("<f>", details);                            // text stays text, never a formula
    }

    // ---- Migration and permissions ------------------------------------------------------------------------
    [Fact]
    public void MigrationMatchesTheCatalogue()
    {
        var root = RepoRoot();
        var migration = File.ReadAllText(Path.Combine(root, "database", "migrations", "078-customer-tax-invoices.sql"));
        var verify = File.ReadAllText(Path.Combine(root, "database", "scripts", "143-verify-customer-tax-invoices.sql"));
        var rollback = File.ReadAllText(Path.Combine(root, "database", "scripts", "144-rollback-customer-tax-invoices.sql"));
        Assert.Equal(["TAXINVOICES.SYNC", "TAXINVOICES.VIEW"], AdminSecurity.AdminPermissions.Migration078Codes.Order(StringComparer.Ordinal));
        foreach (var code in AdminSecurity.AdminPermissions.Migration078Codes)
        {
            Assert.Contains($"VALUES (NEWID(), '{code}'", migration);
            Assert.Contains($"permission (''{code}'')", verify);
            Assert.True(AdminSecurity.AdminPermissions.IsCatalogued(code));
        }
        Assert.DoesNotContain(AdminSecurity.AdminPermissions.MigrationCodes, c => c.StartsWith("TAXINVOICES.", StringComparison.Ordinal));
        const string marker = "A0000078-0000-4000-8000-000000000078";
        Assert.All(new[] { migration, verify, rollback }, sql => Assert.Contains(marker, sql));
        Assert.All(new[] { migration, verify, rollback }, sql => Assert.Contains("IF DB_NAME() <> N'TAPortalSys'", sql));
        Assert.DoesNotContain("STRING_AGG", migration + verify + rollback);
        Assert.DoesNotContain("CREATE OR ALTER", migration + verify + rollback);
        Assert.Contains("VERIFY_STATUS=NOT_APPLIED", verify);
        Assert.DoesNotMatch(@"(?im)^\s*(UPDATE|DELETE)\b", migration);
        Assert.All(Regex.Matches(rollback, @"(?im)^DELETE [^\r\n]+").Select(m => m.Value), d => Assert.Contains("CreatedBy = @Marker", d));

        // 079: the Source column (QUERY / SCO) for cash-register invoices.
        var m079 = File.ReadAllText(Path.Combine(root, "database", "migrations", "079-tax-invoice-source.sql"));
        var v145 = File.ReadAllText(Path.Combine(root, "database", "scripts", "145-verify-tax-invoice-source.sql"));
        var r146 = File.ReadAllText(Path.Combine(root, "database", "scripts", "146-rollback-tax-invoice-source.sql"));
        Assert.All(new[] { m079, v145, r146 }, sql => Assert.Contains("IF DB_NAME() <> N'TAPortalSys'", sql));
        Assert.Contains("VERIFY_STATUS=NOT_APPLIED", v145);
        Assert.Contains("CHECK (Source IN (''QUERY'', ''SCO''))", m079);
        Assert.DoesNotMatch(@"(?im)^\s*(UPDATE|DELETE)\b", m079 + r146);
        Assert.DoesNotContain("STRING_AGG", m079 + v145 + r146);
    }

    // The admin shell swaps page content in place and fires "ta:load" (ta-shell.js): a script that only ran on the first
    // page load never set up the CAPTCHA box when the tab was opened from another page (operator 2026-12-01).
    [Fact]
    public void ScriptSetsUpAgainAfterEveryShellSwap()
    {
        var js = File.ReadAllText(Path.Combine(RepoRoot(), "src", "TAPortal.Web", "wwwroot", "js", "ta-taxinvoice.js"));
        Assert.Contains("addEventListener('ta:load', init)", js);
        Assert.Contains("data-ta-captcha", js);
        Assert.Contains("dataset.taBound", js);
    }

    // ---- Customer workspace ---------------------------------------------------------------------------------
    [Fact]
    public async Task WorkspaceTabAsksForAnAccountWhenTheCustomerHasNone()
    {
        using var f = Factory(out var store, out _);
        store.Account = null;
        var html = WebUtility.HtmlDecode(await Client(f).GetStringAsync($"/customers/taxinvoices/{A}"));
        Assert.Matches("aria-current=\"page\"[^>]*data-ta-tab=\"tax-invoices\"", html);
        Assert.Contains("data-ta-taxinvoice-noaccount", html);
        Assert.Contains("data-ta-taxinvoice-empty", html);
        Assert.DoesNotContain("data-ta-taxinvoice-sync", html);
    }

    [Fact]
    public async Task SyncLogsInWithTheTypedCaptchaStoresInvoicesAndFetchesXml()
    {
        using var f = Factory(out var store, out var portal);
        var client = Client(f);
        var path = $"/customers/taxinvoices/{A}";
        var page = WebUtility.HtmlDecode(await client.GetStringAsync(path));
        Assert.Contains("data-ta-captcha", page);
        var token = WebUtility.HtmlDecode(Regex.Match(page, "data-ta-taxinvoice-form[^>]*>\\s*<input name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"").Groups[1].Value);
        if (token.Length == 0) token = WebUtility.HtmlDecode(Regex.Match(page, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);

        using (var captcha = JsonDocument.Parse(await client.GetStringAsync($"/customers/taxinvoicecaptcha/{A}")))
        {
            Assert.Equal("key-1", captcha.RootElement.GetProperty("key").GetString());
            Assert.StartsWith("data:image/svg+xml;base64,", captcha.RootElement.GetProperty("image").GetString());
        }

        var response = await client.PostAsync($"/customers/synctaxinvoices/{A}", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["from"] = "2026-10-01", ["to"] = "2026-10-31", ["direction"] = "", ["downloadXml"] = "true",
            ["captchaKey"] = "key-1", ["captchaValue"] = " ab12c "
        }));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(("0309999999", "secret-pw", "key-1", "ab12c"), portal.Logins.Single());
        Assert.Equal(2, store.Invoices.Count);                       // one purchase + one sold invoice from the fake
        Assert.All(store.Invoices, i => Assert.NotNull(i.Xml));
        Assert.Equal("SUCCEEDED", store.Syncs.Single().Status);
        Assert.Equal(Actor, store.Syncs.Single().Actor);
        Assert.Equal([Actor], store.SecretReads);

        // Same staff member, same customer: the session is reused, no second login.
        var again = WebUtility.HtmlDecode(await client.GetStringAsync(path + "?from=2026-10-01&to=2026-10-31"));
        Assert.Contains("data-ta-taxinvoice-session", again);
        Assert.DoesNotContain("data-ta-captcha-img", again);
        Assert.Contains("data-ta-taxinvoice-row", again);
        var xml = await client.GetAsync($"/customers/taxinvoicexml/{A}?invoiceId={store.Invoices[0].Id}");
        Assert.Equal("application/xml", xml.Content.Headers.ContentType!.MediaType);
    }

    [Fact]
    public async Task ARangeLongerThanAQuarterIsRefusedWithoutCallingTheTaxPortal()
    {
        using var f = Factory(out var store, out var portal);
        var client = Client(f);
        var token = WebUtility.HtmlDecode(Regex.Match(await client.GetStringAsync($"/customers/taxinvoices/{A}"), "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
        var response = await client.PostAsync($"/customers/synctaxinvoices/{A}", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["from"] = "2026-01-01", ["to"] = "2026-10-31", ["captchaKey"] = "k", ["captchaValue"] = "v"
        }));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Empty(portal.Logins);
        Assert.Empty(store.SecretReads);
        Assert.Empty(store.Syncs);
    }

    [Fact]
    public async Task CashRegisterInvoicesAreDownloadedOnePagePerTypedCaptcha()
    {
        using var f = Factory(out var store, out var portal);
        var client = Client(f);
        var path = $"/customers/taxinvoices/{A}";
        var token = WebUtility.HtmlDecode(Regex.Match(await client.GetStringAsync(path), "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
        Task<HttpResponseMessage> Post(string url, Dictionary<string, string> data, bool json = false)
        {
            data["__RequestVerificationToken"] = token;
            var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new FormUrlEncodedContent(data) };
            if (json) request.Headers.Accept.ParseAdd("application/json");
            return client.SendAsync(request);
        }

        // Log in and start: purchase only, 5 days = one period.
        var start = await Post($"/customers/synctaxinvoices/{A}", new() { ["from"] = "2026-10-01", ["to"] = "2026-10-05", ["direction"] = "PURCHASE", ["mode"] = "sco", ["captchaKey"] = "key-1", ["captchaValue"] = "LOGIN" });
        Assert.Equal(HttpStatusCode.Redirect, start.StatusCode);
        Assert.Single(portal.Logins);
        Assert.Empty(portal.ScoPages);                                   // nothing fetched before a page CAPTCHA is typed
        var page = WebUtility.HtmlDecode(await client.GetStringAsync(path + "?from=2026-10-01&to=2026-10-05"));
        Assert.Contains("data-ta-sco-form", page);
        Assert.Contains("01/10–05/10/2026", page);

        async Task<JsonElement> Step(string value)
        {
            var r = await Post($"/customers/taxinvoicescostep/{A}", new() { ["captchaKey"] = "key-1", ["captchaValue"] = value }, json: true);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            return JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement.Clone();
        }
        var bad = await Step("bad");
        Assert.True(bad.GetProperty("active").GetBoolean());
        Assert.Contains("captcha", bad.GetProperty("message").GetString(), StringComparison.OrdinalIgnoreCase);
        var first = await Step("P1");
        Assert.True(first.GetProperty("active").GetBoolean());
        Assert.False(first.GetProperty("done").GetBoolean());
        var second = await Step("P2");
        Assert.True(second.GetProperty("done").GetBoolean());
        Assert.Equal(2, second.GetProperty("received").GetInt32());
        Assert.Equal([(null, "key-1", "P1"), ("s1", "key-1", "P2")], portal.ScoPages);
        Assert.All(store.Invoices, i => Assert.Equal("SCO", i.Record.Source));
        Assert.Equal("SUCCEEDED", store.Syncs.Single().Status);
        Assert.DoesNotContain("data-ta-sco-form", WebUtility.HtmlDecode(await client.GetStringAsync(path)));

        // Their XML comes from the cash-register family; the ZIP keeps them apart and Excel lists them.
        var xml = await Post($"/customers/taxinvoicemissingxml/{A}", new() { ["from"] = "2026-10-01", ["to"] = "2026-10-05" });
        Assert.Equal(HttpStatusCode.Redirect, xml.StatusCode);
        Assert.Equal([Tax.GdtInvoiceSource.Sco, Tax.GdtInvoiceSource.Sco], portal.XmlSources);
        using (var zip = new ZipArchive(await client.GetStreamAsync($"/customers/taxinvoicexmlzip/{A}?from=2026-10-01&to=2026-10-05")))
            Assert.All(zip.Entries, e => Assert.StartsWith("MuaVao/MayTinhTien/MUAVAO_0101234567_1C26MAA_", e.FullName));
        var excel = await client.GetAsync($"/customers/taxinvoiceexcel/{A}?from=2026-10-01&to=2026-10-05");
        Assert.Equal(Tax.TaxInvoiceExcel.ContentType, excel.Content.Headers.ContentType!.MediaType);
        using (var book = new ZipArchive(await excel.Content.ReadAsStreamAsync()))
        using (var reader = new StreamReader(book.GetEntry("xl/worksheets/sheet3.xml")!.Open()))
            Assert.Contains("Giấy A4", await reader.ReadToEndAsync());
    }

    // ---- helpers ---------------------------------------------------------------------------------------------
    private static Tax.GdtInvoicePortal Client(FakeHandler handler) =>
        new(new HttpClient(handler), Options.Create(new Tax.GdtPortalOptions { BaseUrl = "https://gdt.test/api", SiteUrl = "https://gdt.test" }));

    private static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "TAPortal.sln"))) dir = dir.Parent;
        return dir!.FullName;
    }

    private static HttpClient Client(WebApplicationFactory<admin::Program> f) =>
        f.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost"), HandleCookies = true });

    private static WebApplicationFactory<admin::Program> Factory(out MemoryStore store, out RecordingPortal portal)
    {
        var s = store = new MemoryStore();
        var p = portal = new RecordingPortal();
        return new WebApplicationFactory<admin::Program>().WithWebHostBuilder(b => b.UseEnvironment("Development")
            .ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?> { ["Database:ConnectionString"] = "INVALID: tests must never use SQL" }))
            .ConfigureTestServices(services =>
            {
                services.AddDataProtection().UseEphemeralDataProtectionProvider();
                services.RemoveAll<AdminServices.ICustomerAdminStore>();
                services.AddSingleton<AdminServices.ICustomerAdminStore>(new Customers());
                services.RemoveAll<Tax.ITaxInvoiceStore>();
                services.AddSingleton<Tax.ITaxInvoiceStore>(s);
                services.RemoveAll<Tax.IGdtInvoicePortal>();
                services.AddSingleton<Tax.IGdtInvoicePortal>(p);
                services.RemoveAll<AdminServices.ICustomerSecretProtector>();
                services.AddSingleton<AdminServices.ICustomerSecretProtector>(new PlainProtector());
                services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestScheme, _ => { });
                services.PostConfigure<AuthenticationOptions>(o => { o.DefaultScheme = TestScheme; o.DefaultAuthenticateScheme = TestScheme; o.DefaultChallengeScheme = TestScheme; o.DefaultForbidScheme = TestScheme; });
            }));
    }

    private sealed class Customers : AdminServices.ICustomerAdminStore
    {
        public Task<AdminModels.CustomerEditVm?> GetAsync(Guid customerId) => Task.FromResult(customerId == A
            ? new AdminModels.CustomerEditVm { Id = A, Code = "KH-TAX", Name = "Công ty Thuế", TaxCode = "0309999999", Status = "ACTIVE", IsActive = true }
            : null);
        public Task<AdminServices.CustomerChangeResult> CreateAsync(AdminModels.CustomerEditVm vm, Guid? actorId) => throw new NotSupportedException();
        public Task<AdminServices.CustomerChangeResult> UpdateAsync(AdminModels.CustomerEditVm vm, Guid? actorId) => throw new NotSupportedException();
    }

    // Context-bound like the real protector: the "ciphertext" is the context followed by the plaintext.
    private sealed class PlainProtector : AdminServices.ICustomerSecretProtector
    {
        public bool Enabled => true;
        public byte[] Protect(string plaintext, string context) => Encoding.UTF8.GetBytes(context + "#" + plaintext);
        public string? Unprotect(byte[] ciphertext, string context)
        {
            var s = Encoding.UTF8.GetString(ciphertext);
            return s.StartsWith(context + "#", StringComparison.Ordinal) ? s[(context.Length + 1)..] : null;
        }
    }

    public sealed record StoredInvoice(Guid Id, Tax.TaxInvoiceRecord Record)
    {
        public Tax.GdtXmlFile? Xml { get; set; }
    }

    public sealed class MemoryStore : Tax.ITaxInvoiceStore
    {
        public Tax.TaxPortalAccount? Account { get; set; } = new(AccountId, "0309999999", true, "ACTIVE");
        public List<StoredInvoice> Invoices { get; } = [];
        public List<(Guid Id, string Status, Guid Actor)> Syncs { get; } = [];
        public List<Guid> SecretReads { get; } = [];

        public Task<Tax.TaxPortalAccount?> GetPortalAccountAsync(Guid customerId) => Task.FromResult(customerId == A ? Account : null);

        public Task<Tax.TaxPortalLoginSecret> ReadLoginSecretAsync(Guid customerId, Guid actor, string? ip)
        {
            if (Account is null) return Task.FromResult(new Tax.TaxPortalLoginSecret(Tax.TaxPortalLoginOutcome.NoAccount, Guid.Empty, null, null));
            SecretReads.Add(actor);
            var context = AdminServices.CustomerSecretContext.For(customerId, AccountId, AdminServices.SecretField.Password);
            return Task.FromResult(new Tax.TaxPortalLoginSecret(Tax.TaxPortalLoginOutcome.Ready, AccountId, Account.Username, new PlainProtector().Protect("secret-pw", context)));
        }

        public Task<Tax.TaxInvoiceUpsertResult> UpsertAsync(Guid customerId, IReadOnlyList<Tax.TaxInvoiceRecord> invoices)
        {
            int inserted = 0, updated = 0;
            foreach (var i in invoices)
            {
                var at = Invoices.FindIndex(x => x.Record.Direction == i.Direction && x.Record.Key == i.Key);
                if (at >= 0) { Invoices[at] = new StoredInvoice(Invoices[at].Id, i) { Xml = Invoices[at].Xml }; updated++; }
                else { Invoices.Add(new StoredInvoice(Guid.NewGuid(), i)); inserted++; }
            }
            return Task.FromResult(new Tax.TaxInvoiceUpsertResult(inserted, updated));
        }

        private static Tax.TaxInvoiceRow Row(StoredInvoice s)
        {
            var r = s.Record;
            return new(s.Id, r.Direction, r.SellerTaxCode, r.SellerName, r.BuyerTaxCode, r.BuyerName, r.TemplateCode, r.Series, r.Number, r.InvoiceDate,
                r.AmountBeforeTax, r.TaxAmount, r.TotalAmount, r.Currency, r.Status, r.ProcessStatus, s.Xml is not null, null, DateTime.UtcNow, r.Source);
        }

        public Task<IReadOnlyList<Tax.TaxInvoiceRow>> ListAsync(Guid customerId, Tax.TaxInvoiceFilter filter, int max) =>
            Task.FromResult<IReadOnlyList<Tax.TaxInvoiceRow>>(Invoices.Where(i => i.Record.InvoiceDate >= filter.From && i.Record.InvoiceDate <= filter.To).Select(Row).Take(max).ToList());
        public Task<IReadOnlyList<Tax.TaxInvoiceRow>> MissingXmlAsync(Guid customerId, DateOnly from, DateOnly to, int max) =>
            Task.FromResult<IReadOnlyList<Tax.TaxInvoiceRow>>(Invoices.Where(i => i.Xml is null).Select(Row).Take(max).ToList());
        public Task SaveXmlAsync(Guid customerId, Guid invoiceId, Tax.GdtXmlFile file) { Invoices.Single(i => i.Id == invoiceId).Xml = file; return Task.CompletedTask; }
        public Task SaveXmlErrorAsync(Guid customerId, Guid invoiceId, string error) => Task.CompletedTask;
        public Task<Tax.GdtXmlFile?> GetXmlAsync(Guid customerId, Guid invoiceId) => Task.FromResult(Invoices.SingleOrDefault(i => i.Id == invoiceId)?.Xml);
        public Task<IReadOnlyList<(Tax.TaxInvoiceRow Row, byte[] Xml)>> XmlFilesAsync(Guid customerId, string? direction, DateOnly from, DateOnly to, int max) =>
            Task.FromResult<IReadOnlyList<(Tax.TaxInvoiceRow, byte[])>>(Invoices.Where(i => i.Xml is not null).Select(i => (Row(i), i.Xml!.Content)).ToList());
        public Task<Guid> StartSyncAsync(Guid customerId, DateOnly from, DateOnly to, string directions, Guid actor)
        {
            var id = Guid.NewGuid();
            Syncs.Add((id, "RUNNING", actor));
            return Task.FromResult(id);
        }
        public Task FinishSyncAsync(Guid syncId, string status, int received, int inserted, int xml, string? message)
        {
            var at = Syncs.FindIndex(s => s.Id == syncId);
            Syncs[at] = (syncId, status, Syncs[at].Actor);
            return Task.CompletedTask;
        }
        public Task<IReadOnlyList<Tax.TaxInvoiceSyncRow>> RecentSyncsAsync(Guid customerId, int max) => Task.FromResult<IReadOnlyList<Tax.TaxInvoiceSyncRow>>([]);
        public Task<IReadOnlyList<Tax.TaxInvoiceCustomerSummary>> OverviewAsync() => Task.FromResult<IReadOnlyList<Tax.TaxInvoiceCustomerSummary>>([]);
    }

    public sealed class RecordingPortal : Tax.IGdtInvoicePortal
    {
        public List<(string User, string Password, string Key, string Value)> Logins { get; } = [];

        public Task<Tax.GdtCaptcha> GetCaptchaAsync(CancellationToken ct = default) => Task.FromResult(new Tax.GdtCaptcha("key-1", "<svg xmlns=\"http://www.w3.org/2000/svg\"><path d=\"M1 1Z\"/></svg>"));

        public Task<string> LoginAsync(string username, string password, string captchaKey, string captchaValue, CancellationToken ct = default)
        {
            Logins.Add((username, password, captchaKey, captchaValue));
            return Task.FromResult("tok-1");
        }

        public List<(string? State, string? Key, string? Value)> ScoPages { get; } = [];
        public List<Tax.GdtInvoiceSource> XmlSources { get; } = [];

        // Ordinary invoices: one per direction. Cash-register invoices: two pages (number 1, then 2) per period;
        // a CAPTCHA typed as "bad" is refused like GDT does.
        public Task<Tax.GdtInvoicePage> ListAsync(string token, Tax.GdtInvoiceSource source, Tax.GdtInvoiceDirection direction, DateOnly from, DateOnly to, string? state,
            string? captchaKey = null, string? captchaValue = null, CancellationToken ct = default)
        {
            Assert.Equal("tok-1", token);
            var buyer = direction == Tax.GdtInvoiceDirection.Purchase ? "0309999999" : "0300000002";
            var seller = direction == Tax.GdtInvoiceDirection.Purchase ? "0101234567" : "0309999999";
            var series = "C26TAA";
            var number = "7";
            string? next = null;
            if (source == Tax.GdtInvoiceSource.Sco)
            {
                if (captchaValue == "bad") throw new Tax.GdtPortalException(Tax.GdtFailure.Captcha, "Mã captcha không đúng hoặc đã hết hạn. Nhập mã mới.");
                ScoPages.Add((state, captchaKey, captchaValue));
                series = "C26MAA";
                number = state is null ? "1" : "2";
                next = state is null ? "s1" : null;
            }
            using var json = JsonDocument.Parse($$"""{"nbmst":"{{seller}}","nbten":"Bán","nmmst":"{{buyer}}","nmten":"Mua","khmshdon":1,"khhdon":"{{series}}","shdon":{{number}},"tdlap":"2026-10-02T17:00:00.000+0000","tgtcthue":100,"tgtthue":8,"tgtttbso":108,"tthai":1,"ttxly":5}""");
            return Task.FromResult(new Tax.GdtInvoicePage([json.RootElement.Clone()], 1, next));
        }

        public Task<Tax.GdtXmlFile> ExportXmlAsync(string token, Tax.GdtInvoiceSource source, Tax.GdtInvoiceKey key, CancellationToken ct = default)
        {
            XmlSources.Add(source);
            return Task.FromResult(new Tax.GdtXmlFile("x.xml", Encoding.UTF8.GetBytes(SampleXml)));
        }
    }

    public sealed record SentRequest(string Uri, string? Body, string? Authorization);

    public sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<SentRequest> Requests { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(new(request.RequestUri!.AbsoluteUri, request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken), request.Headers.Authorization?.ToString()));
            return respond(request);
        }
    }

    private sealed class TestAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var claims = new[] { new Claim(ClaimTypes.NameIdentifier, Actor.ToString()), new Claim(ClaimTypes.Name, "safe-tax"), new Claim("display_name", "Safe Tax"), new Claim(ClaimTypes.Role, "SYS_ADMIN") };
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, TestScheme)), TestScheme)));
        }
    }
}
