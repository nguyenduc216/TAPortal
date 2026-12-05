using System.Text.RegularExpressions;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TACustomerPortal.Web.Services;
using TAPortal.Integrations.Branding;
using TAPortal.Integrations.Tingee;
using static TACustomerPortal.Tests.SafeCustomerPaymentsTests;

namespace TACustomerPortal.Tests;

// Product catalogue (migration 034) and per-customer prices: catalogue prices include VAT, order lines convert them to the
// price before tax; a price the user chose to keep for a customer is offered on that customer's next orders. No SQL.
public sealed class SafeCustomerProductsTests
{
    [Theory]
    [InlineData(100_000, "8", 92_593)]
    [InlineData(110_000, "10", 100_000)]
    [InlineData(55_000, "0", 55_000)]
    [InlineData(55_000, "-2", 55_000)]
    [InlineData(105_000, "5", 100_000)]
    public void PriceIncludingVatBecomesThePriceBeforeTax(decimal withTax, string rate, decimal before) =>
        Assert.Equal(before, OrderMath.PriceBeforeTax(withTax, rate));

    [Fact]
    public void AVatInclusiveLineChargesExactlyQuantityTimesPrice()
    {
        var line = OrderMath.LineWithTax(1, " Cà phê ", "Ly", 2, 35_000, "8");
        Assert.Equal((70_000m, 64_815m, 5_185m, 32_407m, "Cà phê"), (line.Total, line.AmountBeforeTax, line.TaxAmount, line.UnitPrice, line.ItemName));
        Assert.Equal(55_000, OrderMath.LineWithTax(1, "x", null, 1, 55_000, "-1").Total);
        Assert.Equal(0, OrderMath.LineWithTax(1, "x", null, 1, 55_000, "-1").TaxAmount);
    }

    [Fact]
    public async Task OwnerAddsAProductWithImageAndSeesItListed()
    {
        using var f = Factory("OWNER", out _, out _);
        var products = Store(f);
        var c = Client(f);
        var token = await Token(c, "/products/create");
        using var form = new MultipartFormDataContent
        {
            { new StringContent(token), "__RequestVerificationToken" }, { new StringContent("Cà phê sữa"), "Name" }, { new StringContent("Ly"), "UnitName" },
            { new StringContent("35000"), "Price" }, { new StringContent("8"), "TaxRate" }, { new StringContent("true"), "IsActive" },
        };
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0 };
        form.Add(new ByteArrayContent(png), "image", "cafe.png");
        var response = await c.PostAsync("/products/create", form);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var saved = Assert.Single(products.Products, p => p.Customer == A).Product;
        Assert.Equal(("Cà phê sữa", "Ly", 35_000m, "8", true), (saved.Name, saved.UnitName, saved.Price, saved.TaxRateCode, saved.IsActive));
        Assert.NotNull(products.Images[saved.Id]);

        var list = WebUtility.HtmlDecode(await c.GetStringAsync("/products"));
        Assert.Contains("Cà phê sữa", list);
        Assert.Contains("35.000 ₫", list);
        Assert.Contains("/Products/Image/" + saved.Id, list);
        Assert.Equal("image/png", (await c.GetAsync("/products/image/" + saved.Id)).Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task ProductFormRefusesAFractionalPriceAndViewersCannotEdit()
    {
        using var owner = Factory("OWNER", out _, out _);
        var c = Client(owner);
        var response = await Post(c, "/products/create", await Token(c, "/products/create"), new() { ["Name"] = "Gói", ["Price"] = "1000.5", ["TaxRate"] = "0", ["IsActive"] = "true" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("không lẻ", WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
        Assert.Empty(Store(owner).Products);

        using var viewer = Factory("VIEWER", out _, out _);
        Assert.Equal(HttpStatusCode.Forbidden, (await Client(viewer).GetAsync("/products/create")).StatusCode);
    }

    [Fact]
    public async Task OtherCompaniesProductsAreNeverShownOrUsed()
    {
        using var f = Factory("OWNER", out var store, out _);
        var products = Store(f);
        var foreign = products.Add(B, "Hàng công ty B", 50_000, "0");
        var c = Client(f);
        Assert.DoesNotContain("Hàng công ty B", WebUtility.HtmlDecode(await c.GetStringAsync("/products")));
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/products/edit/" + foreign.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/products/image/" + foreign.Id)).StatusCode);

        var bank = Ready(store);
        var response = await Post(c, "/orders/create", await Token(c, "/orders/create"), Order(bank, null, (foreign.Id, "Hàng công ty B", "50000", "0", false)));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("sản phẩm không tồn tại", WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
        Assert.Empty(store.Orders);
    }

    [Fact]
    public async Task TypedLinesTakeTheProductOfTheSameNameOrBecomeOneNewProduct()
    {
        using var f = Factory("OWNER", out var store, out _);
        var products = Store(f);
        var cafe = products.Add(A, "Cà phê sữa", 35_000, "8", unit: "Ly");
        var bank = Ready(store);
        var c = Client(f);
        var data = Order(bank, null,
            (Guid.Empty, "  cà phê   SỮA ", "35000", "8", false),   // the catalogue's product, typed loosely
            (Guid.Empty, "Phí dịch vụ tháng", "200000", "8", false),  // new
            (Guid.Empty, "phí dịch vụ  tháng", "200000", "8", false)); // the same new name again in this order
        data["Lines[1].UnitName"] = "Lần";
        data["PricesIncludeTax"] = "false";
        Assert.Equal(HttpStatusCode.Redirect, (await Post(c, "/orders/create", await Token(c, "/orders/create"), data)).StatusCode);
        var lines = store.Orders.Single().Order.Lines;
        Assert.Equal(cafe.Id, lines[0].ProductId);
        var created = Assert.Single(products.Products, p => p.Product.Name == "Phí dịch vụ tháng").Product;
        Assert.Equal((created.Id, created.Id), (lines[1].ProductId, lines[2].ProductId));
        Assert.Equal(("Lần", 200_000m, "8", false, true), (created.UnitName, created.Price, created.TaxRateCode, created.PriceIncludesTax, created.IsActive));
        Assert.Equal(216_000m, created.PriceWithTax);
        Assert.Equal(2, products.Products.Count);

        // The order form offers the names to pick while typing.
        var html = WebUtility.HtmlDecode(await c.GetStringAsync("/orders/create"));
        Assert.Contains("list=\"cpProductNames\"", html);
        Assert.Contains("<option value=\"Phí dịch vụ tháng\" label=\"200.000 ₫ chưa VAT / Lần\"></option>", html);
    }

    [Fact]
    public async Task AProductPriceIsWithOrWithoutVatStartingFromThePaymentSettings()
    {
        using var f = Factory("OWNER", out var store, out _);
        var products = Store(f);
        await store.SaveSettingsAsync(A, PaymentSettings.Default with { PricesIncludeTaxDefault = false }, Guid.Empty);
        var c = Client(f);
        var form = WebUtility.HtmlDecode(await c.GetStringAsync("/products/create"));
        Assert.Contains("Đơn giá chưa VAT (₫)", form);
        Assert.DoesNotContain("name=\"PriceIncludesTax\" value=\"true\" checked", form);
        var r = await Post(c, "/products/create", await Token(c, "/products/create"),
            new() { ["Name"] = "Gói tháng", ["Price"] = "100000", ["TaxRate"] = "10", ["IsActive"] = "true", ["PriceIncludesTax"] = "false" });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        var p = Assert.Single(products.Products).Product;
        Assert.Equal((100_000m, false, 110_000m), (p.Price, p.PriceIncludesTax, p.PriceWithTax));
        Assert.Contains("chưa VAT", WebUtility.HtmlDecode(await c.GetStringAsync("/products")));
        // The order form works with prices including VAT: the product is offered at 110 000.
        Ready(store);
        Assert.Contains("\"price\":110000", await c.GetStringAsync("/orders/create"));
    }

    [Fact]
    public async Task ThePriceBoxShowsThousandsDotsAndPostsThePlainNumber()
    {
        using var f = Factory("OWNER", out _, out _);
        var fee = Store(f).Add(A, "Phí dịch vụ tháng", 2_000_000, "8", unit: "Lần");
        var html = WebUtility.HtmlDecode(await Client(f).GetStringAsync("/products/edit/" + fee.Id));
        Assert.Contains("value=\"2.000.000\" type=\"text\" inputmode=\"numeric\"", html);
        Assert.Contains("<input type=\"hidden\" name=\"Price\" value=\"2000000\" data-cp-price />", html);
        Assert.DoesNotContain("type=\"number\"", html);
    }

    [Fact]
    public async Task OrderFormListsActiveProductsWithTheCustomersOwnPrice()
    {
        using var f = Factory("OWNER", out var store, out _);
        var products = Store(f);
        var cafe = products.Add(A, "Cà phê sữa", 35_000, "8", unit: "Ly");
        products.Add(A, "Món ngừng bán", 10_000, "0", active: false);
        var buyer = Guid.NewGuid();
        store.Contacts.Add((A, Contact(buyer, "KH001", "Quán Xanh")));
        products.Prices[(buyer, cafe.Id)] = 32_000;
        Ready(store);
        var c = Client(f);
        var html = WebUtility.HtmlDecode(await c.GetStringAsync("/orders/create?contactId=" + buyer));
        Assert.Contains("data-cp-open-products", html);
        Assert.Contains("Đơn giá đã gồm VAT", html);   // the per-order switch; prices before VAT by default
        Assert.Contains("name=\"PricesIncludeTax\" value=\"true\"", html);
        var json = System.Text.RegularExpressions.Regex.Match(html, "data-cp-products>(.*?)</script>").Groups[1].Value;
        var list = JsonDocument.Parse(json).RootElement;
        Assert.Equal(1, list.GetArrayLength());   // inactive products are not offered
        Assert.Equal("Cà phê sữa", list[0].GetProperty("name").GetString());
        Assert.Contains("32000", System.Text.RegularExpressions.Regex.Match(html, "data-cp-buyer-prices>(.*?)</script>").Groups[1].Value);

        var prices = JsonDocument.Parse(await c.GetStringAsync("/orders/buyerprices?contactId=" + buyer)).RootElement;
        Assert.Equal(32_000, prices.GetProperty(cafe.Id.ToString()).GetDecimal());
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/orders/buyerprices?contactId=" + Guid.NewGuid())).StatusCode);
    }

    [Fact]
    public async Task OrderWithAProductConvertsTheVatInclusivePriceAndKeepsTheChosenCustomerPrice()
    {
        using var f = Factory("OWNER", out var store, out _);
        var products = Store(f);
        var cafe = products.Add(A, "Cà phê sữa", 35_000, "8", unit: "Ly");
        var tea = products.Add(A, "Trà đào", 30_000, "8", unit: "Ly");
        var buyer = Guid.NewGuid();
        store.Contacts.Add((A, Contact(buyer, "KH001", "Quán Xanh")));
        var bank = Ready(store);
        var c = Client(f);
        var response = await Post(c, "/orders/create", await Token(c, "/orders/create"), Order(bank, buyer,
            (cafe.Id, "Cà phê sữa", "32400", "8", true),     // new price, user chose to keep it
            (tea.Id, "Trà đào", "28000", "8", false)));     // new price, not kept
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var order = store.Orders.Single().Order;
        Assert.Equal(30_000, order.Lines[0].UnitPrice);   // 32 400 incl. 8% → 30 000 before tax
        Assert.Equal(64_800, order.Lines[0].Total);       // quantity 2
        Assert.Equal(cafe.Id, order.Lines[0].ProductId);
        Assert.Equal(25_926, order.Lines[1].UnitPrice);   // 28 000 / 1.08
        Assert.Equal(32_400, products.Prices[(buyer, cafe.Id)]);
        Assert.False(products.Prices.ContainsKey((buyer, tea.Id)));

        // Back to the catalogue price and kept: the customer's own price is removed.
        var again = await Post(c, "/orders/create", await Token(c, "/orders/create"), Order(bank, buyer, (cafe.Id, "Cà phê sữa", "35000", "8", true)));
        Assert.Equal(HttpStatusCode.Redirect, again.StatusCode);
        Assert.False(products.Prices.ContainsKey((buyer, cafe.Id)));
    }

    [Fact]
    public async Task PricesAreNotKeptForAWalkInCustomerAndOldFormsKeepPricesBeforeTax()
    {
        using var f = Factory("OWNER", out var store, out _);
        var products = Store(f);
        var cafe = products.Add(A, "Cà phê sữa", 35_000, "8");
        var bank = Ready(store);
        var c = Client(f);
        var data = Order(bank, null, (cafe.Id, "Cà phê sữa", "30000", "8", true));
        data.Remove("PricesIncludeTax");   // a form without the field: price before tax, as before
        Assert.Equal(HttpStatusCode.Redirect, (await Post(c, "/orders/create", await Token(c, "/orders/create"), data)).StatusCode);
        Assert.Equal(30_000, store.Orders.Single().Order.Lines[0].UnitPrice);
        Assert.Empty(products.Prices);
    }

    [Fact]
    public async Task ProductPageListsAndRemovesCustomerPrices()
    {
        using var f = Factory("OWNER", out var store, out _);
        var products = Store(f);
        var cafe = products.Add(A, "Cà phê sữa", 35_000, "8");
        var buyer = Guid.NewGuid();
        store.Contacts.Add((A, Contact(buyer, "KH001", "Quán Xanh")));
        products.Prices[(buyer, cafe.Id)] = 32_000;
        var c = Client(f);
        var html = WebUtility.HtmlDecode(await c.GetStringAsync("/products/edit/" + cafe.Id));
        Assert.Contains("Quán Xanh", html);
        Assert.Contains("32.000 ₫", html);
        Assert.Contains("−3.000 ₫", html);
        Assert.Contains("1 khách", WebUtility.HtmlDecode(await c.GetStringAsync("/products")));
        var response = await Post(c, "/products/removeprice/" + cafe.Id, await Token(c, "/products/edit/" + cafe.Id), new() { ["buyerId"] = buyer.ToString() });
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Empty(products.Prices);
    }

    [Fact]
    public async Task DeactivatedProductStaysListedButLeavesThePicker()
    {
        using var f = Factory("OWNER", out var store, out _);
        var products = Store(f);
        var cafe = products.Add(A, "Cà phê sữa", 35_000, "8");
        Ready(store);
        var c = Client(f);
        var response = await Post(c, "/products/setactive/" + cafe.Id, await Token(c, "/products"), new() { ["active"] = "false" });
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("Ngừng bán", WebUtility.HtmlDecode(await c.GetStringAsync("/products")));
        Assert.DoesNotContain("data-cp-open-products", await c.GetStringAsync("/orders/create"));
    }

    [Fact]
    public async Task MenuShowsProducts()
    {
        using var f = Factory("VIEWER", out _, out _);
        Assert.Contains("href=\"/Products\"", await Client(f).GetStringAsync("/products"));
    }

    private const string SaleUrl = @"https://app\.hoadontudong\.vn/sp/[A-Za-z0-9_-]{32}";

    [Fact]
    public async Task AProductHasItsOwnQrAndSalePageThatMakesTheOrderForTheBuyer()
    {
        // Operator 2026-12-03: description, an internal QR per product, and a public sale page that makes the order and its QR.
        using var f = Factory("OWNER", out var store, out _);
        Ready(store);
        var product = Store(f).Add(A, "Gói Tiêu chuẩn", 899_000m, "8", "Gói") with { Description = "2.000 giao dịch tiền về\n3 workspace" };
        Store(f).Products[^1] = (A, product);
        var c = Client(f);
        // Operator 2026-12-03: no sale page until "QR và trang bán hàng" is ticked on the product.
        var off = WebUtility.HtmlDecode(await c.GetStringAsync($"/products/edit/{product.Id}"));
        Assert.Contains("name=\"Description\"", off);
        Assert.Contains("data-cp-sale-switch", off);
        Assert.DoesNotContain("ShowOnZaloOa", off);
        Assert.False(Regex.IsMatch(off, SaleUrl));
        Assert.Empty(Store(f).SaleTokens);
        var fields = new Dictionary<string, string> { ["Name"] = "Gói Tiêu chuẩn", ["UnitName"] = "Gói", ["Price"] = "899000", ["PriceIncludesTax"] = "true", ["TaxRate"] = "8",
            ["IsActive"] = "true", ["Description"] = "2.000 giao dịch tiền về\n3 workspace", ["SalePageOn"] = "true" };
        var on = await Post(c, $"/products/edit/{product.Id}", await Token(c, $"/products/edit/{product.Id}"), fields);
        Assert.Equal(HttpStatusCode.Redirect, on.StatusCode);
        Assert.EndsWith($"/edit/{product.Id}", on.Headers.Location!.OriginalString, StringComparison.OrdinalIgnoreCase);
        var edit = WebUtility.HtmlDecode(await c.GetStringAsync($"/products/edit/{product.Id}"));
        var url = Regex.Match(edit, SaleUrl).Value;
        Assert.StartsWith("https://app.hoadontudong.vn/sp/", url);
        var path = new Uri(url).AbsolutePath;
        Assert.Equal(url, Regex.Match(WebUtility.HtmlDecode(await c.GetStringAsync($"/products/edit/{product.Id}")), SaleUrl).Value);   // stable
        var qr = await c.GetAsync(path + "/qr.png");
        Assert.Equal("image/png", qr.Content.Headers.ContentType?.MediaType);

        var anon = Client(f);
        var page = WebUtility.HtmlDecode(await anon.GetStringAsync(path));
        Assert.Contains("Gói Tiêu chuẩn", page);
        Assert.Contains("899.000", page);
        Assert.Contains("2.000 giao dịch tiền về", page);
        Assert.Contains("Tiến hành mua hàng", page);
        Assert.DoesNotContain("data-cp-sale-account", page);                   // not a Hóa đơn tự động package
        var token = await Token(anon, path);

        var noPhone = await Post(anon, path, token, new() { ["Quantity"] = "1" });
        Assert.Equal(HttpStatusCode.BadRequest, noPhone.StatusCode);
        Assert.Empty(store.Orders);

        var buy = await Post(anon, path, token, new() { ["Phone"] = "0912 345 678", ["TaxCode"] = "0101234567", ["Quantity"] = "2" });
        Assert.Equal(HttpStatusCode.Redirect, buy.StatusCode);
        // Operator 2026-12-03: back on the sale page with a popup (no payment page: the QR goes to Zalo, or the popup links it).
        Assert.StartsWith(path, buy.Headers.Location!.OriginalString);
        var done = WebUtility.HtmlDecode(await anon.GetStringAsync(buy.Headers.Location!.OriginalString));
        Assert.Contains("data-cp-sale-done", done);
        Assert.Contains("Đã tạo đơn hàng", done);
        Assert.Contains("/pay/", done);                                                       // Zalo not sent here: the payment page link
        Assert.Matches("<img src=\"[^\"]*/pay/[^\"]+/qr.png\"[^>]*data-cp-sale-qr", done);       // operator 2026-12-04: the QR right on the sale page
        var buyer = Assert.Single(store.Contacts, x => x.Customer == A).Contact;
        Assert.Equal(("0912345678", "0101234567", "CÔNG TY TNHH THỬ NGHIỆM", BuyerTypes.Business), (buyer.Phone, buyer.TaxCode, buyer.Name, buyer.Type));   // filled from the tax register
        var order = Assert.Single(store.Orders, x => x.Customer == A).Order;
        Assert.Equal((buyer.Id, 1_798_000m, "Gói Tiêu chuẩn"), (order.ContactId!.Value, order.Amount, order.Description));
        Assert.NotNull(order.QrPayload);

        // A second tap within 30 minutes shows the same order, for the same customer.
        var again = await Post(anon, path, token, new() { ["Phone"] = "0912345678", ["Quantity"] = "2" });
        Assert.Equal(buy.Headers.Location, again.Headers.Location);
        Assert.Single(store.Orders, x => x.Customer == A);
        Assert.Single(store.Contacts, x => x.Customer == A);

        // Unticked: the page closes; ticked again: the same link opens again.
        fields["SalePageOn"] = "false";
        Assert.Equal(HttpStatusCode.Redirect, (await Post(c, $"/products/edit/{product.Id}", await Token(c, $"/products/edit/{product.Id}"), fields)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anon.GetAsync(path)).StatusCode);
        Assert.False(Regex.IsMatch(WebUtility.HtmlDecode(await c.GetStringAsync($"/products/edit/{product.Id}")), SaleUrl));
        fields["SalePageOn"] = "true";
        await Post(c, $"/products/edit/{product.Id}", await Token(c, $"/products/edit/{product.Id}"), fields);
        Assert.Equal(HttpStatusCode.OK, (await anon.GetAsync(path)).StatusCode);

        // Off sale: the page closes.
        await Store(f).SetActiveAsync(A, product.Id, false, Guid.Empty);
        Assert.Equal(HttpStatusCode.NotFound, (await anon.GetAsync(path)).StatusCode);
    }

    private sealed class TakenSignups : ISignupStore
    {
        public HashSet<string> Taken { get; } = [];
        public Dictionary<string, string> Owners { get; } = [];
        public Task<SignupResult> RegisterAsync(SignupRequest request) => throw new InvalidOperationException("not here");
        public Task<bool> UsernameTakenAsync(string username) => Task.FromResult(Taken.Contains(username));
        public Task<string?> OwnerUsernameByPhoneAsync(string phone) => Task.FromResult(Owners.GetValueOrDefault(phone));
        public HashSet<string> TaxAccounts { get; } = [];
        public Task<bool> TaxCodeHasAccountAsync(string taxCode) => Task.FromResult(TaxAccounts.Contains(taxCode));
    }

    [Fact]
    public async Task APackageSalePageAsksForTheSignInNameAndKeepsItWithTheOrder()
    {
        // Operator 2026-12-03: only a product selling a Hóa đơn tự động package (set in T.A Portal) asks for the sign-in name.
        using var plain = Factory("OWNER", out var store, out _);
        Ready(store);
        var signups = new TakenSignups { Taken = { "dathu" } };
        using var f = plain.WithWebHostBuilder(b => Microsoft.AspNetCore.TestHost.WebHostBuilderExtensions.ConfigureTestServices(b, s =>
        {
            Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.RemoveAll<ISignupStore>(s);
            s.AddSingleton<ISignupStore>(signups);
        }));
        var products = Store(f);
        var product = products.Add(A, "Gói Cơ bản", 50_000m, "8") with { SalePageOn = true, ServicePackageId = Guid.NewGuid() };
        products.Products[^1] = (A, product);
        var path = "/sp/" + await products.SaleTokenAsync(A, product.Id);
        var anon = Client(f);
        var page = WebUtility.HtmlDecode(await anon.GetStringAsync(path));
        Assert.Contains("Tài khoản Hóa đơn tự động", page);
        Assert.Contains("name=\"Username\"", page);
        Assert.Contains("data-cp-username-phone", page);

        var token = await Token(anon, path);
        var taken = await Post(anon, path, token, new() { ["Phone"] = "0912345678", ["Username"] = "dathu", ["Quantity"] = "1" });
        Assert.Equal(HttpStatusCode.BadRequest, taken.StatusCode);
        Assert.Contains("đã có người dùng", WebUtility.HtmlDecode(await taken.Content.ReadAsStringAsync()));
        Assert.Empty(store.Orders);

        var ok = await Post(anon, path, token, new() { ["Phone"] = "0912345678", ["Username"] = "AnhTuan.TA", ["Quantity"] = "1", ["IssueInvoice"] = "true" });
        Assert.Equal(HttpStatusCode.Redirect, ok.StatusCode);
        var order = Assert.Single(store.Orders, x => x.Customer == A).Order;
        Assert.Equal("anhtuan.ta", products.SaleUsernames[order.Id]);

        // Operator 2026-12-04: "Xuất hóa đơn điện tử", ticked by default: ticked = issued once paid; not ticked = a draft only,
        // written into the order's history.
        Assert.Matches("name=\"IssueInvoice\" value=\"true\" checked", page);
        Assert.True(order.AutoIssueInvoice);
        Assert.Equal(InvoiceIssueModes.Signed, order.InvoiceIssueMode);
        Assert.Contains(store.Events, e => e.OrderId == order.Id && e.Kind == TAPortal.Integrations.OrderEventKinds.BuyerWantsInvoice);
        var noInvoice = await Post(anon, path, token, new() { ["Phone"] = "0912345678", ["Username"] = "AnhTuan.TA", ["Quantity"] = "1" });
        Assert.Equal(HttpStatusCode.Redirect, noInvoice.StatusCode);
        var draft = Assert.Single(store.Orders, x => x.Customer == A && x.Order.Id != order.Id).Order;   // another choice: another order
        Assert.True(draft.AutoIssueInvoice);
        Assert.Equal(InvoiceIssueModes.Draft, draft.InvoiceIssueMode);
        var choice = Assert.Single(store.Events, e => e.OrderId == draft.Id && e.Kind == TAPortal.Integrations.OrderEventKinds.BuyerNoInvoice);
        Assert.Contains("KHÔNG xuất hóa đơn", choice.Content);
        store.Orders.RemoveAll(x => x.Order.Id == draft.Id);

        // Left empty: the company name, else the phone (operator 2026-12-03).
        var named = await Post(anon, path, token, new() { ["Phone"] = "0987654321", ["Name"] = "Công ty TNHH Bánh Ngọt Lan", ["Quantity"] = "1" });
        Assert.Equal(HttpStatusCode.Redirect, named.StatusCode);
        Assert.Contains("banhngotlan", products.SaleUsernames.Values);
        var nameless = await Post(anon, path, token, new() { ["Phone"] = "0901234567", ["Quantity"] = "1" });
        Assert.Equal(HttpStatusCode.Redirect, nameless.StatusCode);
        Assert.Contains("g0901234567", products.SaleUsernames.Values);                       // "g" + phone (operator 2026-12-03)

        // Operator 2026-12-03: the payment page shows the issued invoice itself (drawn, Zalo's browser cannot open a PDF);
        // downloading the PDF asks for the captcha; the older /invoice link lands on the page.
        var pages = f.Services.GetRequiredService<MemoryOrderPageStore>();
        var payToken = await pages.TokenAsync(A, order.Id);
        Assert.Equal($"/pay/{payToken}#invoice", (await anon.GetAsync($"/pay/{payToken}/invoice")).Headers.Location!.OriginalString);
        var at = store.Orders.FindIndex(x => x.Order.Id == order.Id);
        store.Orders[at] = (A, store.Orders[at].Order with { InvoiceStatus = OrderInvoiceStatus.Issued, InvoiceCode = "HD-1", InvoiceNumber = "00000002", InvoiceLookupCode = "AA5M64YGE" });
        var payPage = WebUtility.HtmlDecode(await anon.GetStringAsync($"/pay/{payToken}"));
        Assert.Contains("/lib/pdfjs/pdf.min.js", payPage);
        Assert.Contains($"data-src=\"/pay/{payToken}/invoice.pdf\"", payPage);
        Assert.Contains($"action=\"/pay/{payToken}/invoice/download\"", payPage);
        Assert.Contains("data-cp-captcha-img", payPage);
        Assert.Contains("data-cp-inv-full", payPage);                                         // tap the invoice: full screen with zoom
        Assert.Contains("data-cp-inv-zoom=\"1\"", payPage);
        Assert.Contains("data-cp-inv-lookup-copy", payPage);                                  // the lookup code has a copy button
        var noCaptcha = await Post(anon, $"/pay/{payToken}/invoice/download", await Token(anon, $"/pay/{payToken}"), new() { ["captchaAnswer"] = "ABCDE" });
        Assert.Equal(HttpStatusCode.Redirect, noCaptcha.StatusCode);                         // wrong captcha: no file
        Assert.Equal($"/pay/{payToken}#invoice", noCaptcha.Headers.Location!.OriginalString);

        // A tax code that already has an account: the popup says the package goes there.
        signups.TaxAccounts.Add("0101234567");
        var known = await Post(anon, path, token, new() { ["Phone"] = "0933333333", ["TaxCode"] = "0101234567", ["Quantity"] = "1" });
        var popup = WebUtility.HtmlDecode(await anon.GetStringAsync(known.Headers.Location!.OriginalString));
        Assert.Contains("data-cp-sale-existing", popup);
        Assert.Contains("gói được cộng vào tài khoản đó", popup);
    }

    // ---- helpers -----------------------------------------------------------------------------------------
    private static MemoryProductStore Store(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> f) => (MemoryProductStore)f.Services.GetRequiredService<IProductStore>();

    private static Guid Ready(MemoryPaymentStore store)
    {
        store.Merchants[A] = 9001;
        var bank = Bank("970418", BankStatus.Active, TingeeAccountTypes.Business) with { VaAccountNumber = "TINGEE8888" };
        store.Banks.Add((A, bank));
        return bank.Id;
    }

    private static Dictionary<string, string> Order(Guid bank, Guid? contact, params (Guid Product, string Name, string Price, string Tax, bool Remember)[] lines)
    {
        var data = new Dictionary<string, string> { ["BankAccountId"] = bank.ToString(), ["QrExpireMinutes"] = "60", ["PricesIncludeTax"] = "true", ["ContactId"] = contact?.ToString() ?? "" };
        for (var n = 0; n < lines.Length; n++)
        {
            var l = lines[n];
            data[$"Lines[{n}].ProductId"] = l.Product == Guid.Empty ? "" : l.Product.ToString();
            data[$"Lines[{n}].ItemName"] = l.Name;
            data[$"Lines[{n}].Quantity"] = n == 0 ? "2" : "1";
            data[$"Lines[{n}].UnitPrice"] = l.Price;
            data[$"Lines[{n}].TaxRate"] = l.Tax;
            data[$"Lines[{n}].RememberPrice"] = l.Remember ? "true" : "false";
        }
        return data;
    }

    public sealed class MemoryProductStore(MemoryPaymentStore payments) : IProductStore
    {
        public List<(Guid Customer, Product Product)> Products { get; } = [];
        public Dictionary<Guid, LogoImage> Images { get; } = [];
        public Dictionary<(Guid Buyer, Guid Product), decimal> Prices { get; } = [];
        public Dictionary<Guid, string> SaleTokens { get; } = [];
        public Dictionary<Guid, string> SaleUsernames { get; } = [];
        public Task SaveSaleUsernameAsync(Guid orderId, string username) { SaleUsernames[orderId] = username; return Task.CompletedTask; }
        public Task<string?> SaleTokenAsync(Guid customerId, Guid productId)
        {
            if (!Products.Any(p => p.Customer == customerId && p.Product.Id == productId)) return Task.FromResult<string?>(null);
            if (!SaleTokens.TryGetValue(productId, out var token)) SaleTokens[productId] = token = SqlOrderPageStore.NewToken();
            return Task.FromResult<string?>(token);
        }
        public Task<SaleProduct?> SaleProductAsync(string token)
        {
            var hit = Products.FirstOrDefault(p => SaleTokens.TryGetValue(p.Product.Id, out var t) && t == token && p.Product.IsActive && p.Product.SalePageOn);
            return Task.FromResult(hit.Product is null ? null : new SaleProduct(hit.Customer, "Công ty A", "0101234567", With(hit.Product)));
        }

        public Product Add(Guid customer, string name, decimal price, string tax, string? unit = null, bool active = true)
        {
            var p = new Product(Guid.NewGuid(), name, unit, price, tax, active, null);
            Products.Add((customer, p));
            return p;
        }

        private Product With(Product p) => p with { ImageAt = Images.TryGetValue(p.Id, out var i) ? i.UpdatedAt : null, CustomPrices = Prices.Keys.Count(k => k.Product == p.Id),
            SaleToken = SaleTokens.TryGetValue(p.Id, out var t) ? t : null };

        public List<(Guid Customer, Guid Product, ProductPicture Picture, LogoImage Image)> Pictures { get; } = [];
        public Task<IReadOnlyList<ProductPicture>> PicturesAsync(Guid customerId, Guid productId) =>
            Task.FromResult<IReadOnlyList<ProductPicture>>(Pictures.Where(x => x.Customer == customerId && x.Product == productId).Select(x => x.Picture).ToList());
        public Task<LogoImage?> PictureAsync(Guid customerId, Guid productId, Guid pictureId) =>
            Task.FromResult(Pictures.Where(x => x.Customer == customerId && x.Product == productId && x.Picture.Id == pictureId).Select(x => x.Image).FirstOrDefault());
        public Task SavePicturesAsync(Guid customerId, Guid productId, IReadOnlyList<LogoImage> add, IReadOnlyCollection<Guid> remove, Guid actor)
        {
            if (!Products.Any(p => p.Customer == customerId && p.Product.Id == productId)) return Task.CompletedTask;
            Pictures.RemoveAll(x => x.Customer == customerId && x.Product == productId && remove.Contains(x.Picture.Id));
            foreach (var image in add) Pictures.Add((customerId, productId, new ProductPicture(Guid.NewGuid(), DateTime.UtcNow), image));
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<Product>> ProductsAsync(Guid customerId) =>
            Task.FromResult<IReadOnlyList<Product>>(Products.Where(p => p.Customer == customerId).Select(p => With(p.Product)).ToList());
        public Task<Product?> ProductAsync(Guid customerId, Guid id) =>
            Task.FromResult(Products.Where(p => p.Customer == customerId && p.Product.Id == id).Select(p => With(p.Product)).FirstOrDefault());
        public Task<Guid> SaveProductAsync(Guid customerId, Product product, LogoImage? image, bool removeImage, Guid actor)
        {
            var id = product.Id == Guid.Empty ? Guid.NewGuid() : product.Id;
            var i = Products.FindIndex(p => p.Customer == customerId && p.Product.Id == id);
            if (product.Id != Guid.Empty && i < 0) return Task.FromResult(Guid.Empty);
            if (i >= 0) Products[i] = (customerId, product with { Id = id }); else Products.Add((customerId, product with { Id = id }));
            if (image is not null) Images[id] = image; else if (removeImage) Images.Remove(id);
            return Task.FromResult(id);
        }
        public Task SetActiveAsync(Guid customerId, Guid id, bool active, Guid actor)
        {
            var i = Products.FindIndex(p => p.Customer == customerId && p.Product.Id == id);
            if (i >= 0) Products[i] = (customerId, Products[i].Product with { IsActive = active });
            return Task.CompletedTask;
        }
        public Task<LogoImage?> ImageAsync(Guid customerId, Guid id) =>
            Task.FromResult(Products.Any(p => p.Customer == customerId && p.Product.Id == id) && Images.TryGetValue(id, out var image) ? image : null);
        public Task<IReadOnlyDictionary<Guid, decimal>> BuyerPricesAsync(Guid customerId, Guid buyerId) =>
            Task.FromResult<IReadOnlyDictionary<Guid, decimal>>(Prices.Where(p => p.Key.Buyer == buyerId && Products.Any(x => x.Customer == customerId && x.Product.Id == p.Key.Product))
                .ToDictionary(p => p.Key.Product, p => p.Value));
        public Task<IReadOnlyList<BuyerPrice>> ProductPricesAsync(Guid customerId, Guid productId) =>
            Task.FromResult<IReadOnlyList<BuyerPrice>>(Prices.Where(p => p.Key.Product == productId)
                .Select(p => (Price: p, Buyer: payments.Contacts.FirstOrDefault(c => c.Customer == customerId && c.Contact.Id == p.Key.Buyer).Contact))
                .Where(x => x.Buyer is not null)
                .Select(x => new BuyerPrice(x.Buyer.Id, x.Buyer.Code, x.Buyer.Name, productId, x.Price.Value, DateTime.UtcNow)).ToList());
        public Task SaveBuyerPricesAsync(Guid customerId, Guid buyerId, IReadOnlyDictionary<Guid, decimal> prices, Guid actor)
        {
            // Same rules as SqlProductStore: only this company's products and buyers; the catalogue price removes the own price.
            if (!payments.Contacts.Any(c => c.Customer == customerId && c.Contact.Id == buyerId)) return Task.CompletedTask;
            foreach (var (productId, price) in prices)
            {
                var product = Products.Where(p => p.Customer == customerId && p.Product.Id == productId).Select(p => p.Product).FirstOrDefault();
                if (product is null) continue;
                if (product.Price == price) Prices.Remove((buyerId, productId)); else Prices[(buyerId, productId)] = price;
            }
            return Task.CompletedTask;
        }
        public Task RemoveBuyerPriceAsync(Guid customerId, Guid buyerId, Guid productId) { Prices.Remove((buyerId, productId)); return Task.CompletedTask; }
    }
}
