using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using TACustomerPortal.Web.Services;
using TAPortal.Integrations.Branding;
using static TACustomerPortal.Tests.SafeCustomerPaymentsTests;

namespace TACustomerPortal.Tests;

// Storefront (operator 2026-12-05): a company's public page with the products ticked "Hiện trên gian hàng", promotion prices,
// several pictures per product shown as a slide on the sale page. No SQL.
public sealed class SafeStorefrontTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0];

    [Theory]
    [InlineData("Công ty TNHH Cà Phê Đất Việt", "ca-phe-dat-viet")]
    [InlineData("CÔNG TY CỔ PHẦN Tư vấn giải pháp T.A", "tu-van-giai-phap-t-a")]
    [InlineData("Công ty A", "cua-hang")]
    [InlineData("Hộ kinh doanh Bún bò Huế O Xuân", "bun-bo-hue-o-xuan")]
    public void TheAddressComesFromTheCompanyName(string name, string slug)
    {
        Assert.Equal(slug, StoreSlug.From(name));
        Assert.True(StoreSlug.IsValid(slug));
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("Ca-phe")]
    [InlineData("-cafe")]
    [InlineData("cafe-")]
    [InlineData("ca--phe")]
    [InlineData("cà-phê")]
    public void AnAddressOutsideTheRulesIsRefused(string slug) => Assert.False(StoreSlug.IsValid(slug));

    [Fact]
    public void APromotionIsSoldWithItsVatAndPercent()
    {
        var p = new Product(Guid.NewGuid(), "Cà phê", "Ly", 50_000, "8", true, null, PromoPrice: 40_000);
        Assert.Equal((true, 40_000m, 50_000m, 20), (p.HasPromo, p.SalePriceWithTax, p.PriceWithTax, p.PromoPercent));
        var beforeTax = p with { PriceIncludesTax = false };
        Assert.Equal((43_200m, 54_000m), (beforeTax.SalePriceWithTax, beforeTax.PriceWithTax));
        Assert.False((p with { PromoPrice = 50_000 }).HasPromo);   // not lower: no promotion
        Assert.Equal(50_000m, (p with { PromoPrice = null }).SalePriceWithTax);
    }

    [Fact]
    public async Task OwnerOpensTheStorefrontAndOnlyTickedProductsAreListed()
    {
        using var f = Factory("OWNER", out var payments, out _);
        var c = Client(f);
        Assert.Contains("Tạo trang gian hàng", WebUtility.HtmlDecode(await c.GetStringAsync("/products")));

        var listed = await SaveProduct(c, "Cà phê sữa", "35000", new() { ["ShowInStore"] = "true", ["PromoPrice"] = "29000", ["PromoLabel"] = "Giảm giá khai trương" });
        await SaveProduct(c, "Trà đào", "30000", new());                                   // not ticked
        var products = Store(f);
        var saved = Assert.Single(products.Products, p => p.Product.Name == "Cà phê sữa").Product;
        Assert.True(saved.SalePageOn);                                                     // the storefront links to its sale page
        Assert.Equal((true, 29_000m, "Giảm giá khai trương"), (saved.ShowInStore, saved.PromoPrice, saved.PromoLabel));

        var form = WebUtility.HtmlDecode(await c.GetStringAsync("/products/store"));
        Assert.Contains("value=\"cua-hang\"", form);                                     // "Công ty A": nothing left of the name
        var post = await Post(c, "/products/store", await Token(c, "/products/store"), new()
        {
            ["IsOn"] = "true", ["Slug"] = "ca-phe-a", ["Tagline"] = "Cà phê rang xay mỗi ngày", ["Hotline"] = "0909 123 456",
            ["Website"] = "caphea.vn", ["Facebook"] = "javascript:alert(1)", ["AccentColor"] = "#15803d",
        });
        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);
        var settings = WebUtility.HtmlDecode(await c.GetStringAsync("/products/store"));
        Assert.Contains("/gian-hang/ca-phe-a", settings);
        Assert.Contains("data-cp-store-qr", settings);

        var anon = Client(f);
        var page = WebUtility.HtmlDecode(await anon.GetStringAsync("/gian-hang/ca-phe-a"));
        Assert.Contains("Công ty A", page);
        Assert.Contains("Cà phê rang xay mỗi ngày", page);
        Assert.Contains("tel:0909123456", page);
        Assert.Contains("href=\"https://caphea.vn/\"", page);
        Assert.DoesNotContain("javascript:", page.Replace("<script>", "").Split("<script>")[0]);   // a link that is not http(s) is dropped
        Assert.Contains("--st-accent:#15803d", page);
        Assert.Contains("data-cp-store-search", page);
        Assert.Contains("Cà phê sữa", page);
        Assert.DoesNotContain("Trà đào", page);
        Assert.Contains("29.000 ₫", page);                                                 // promotion, full price struck through
        Assert.Contains("35.000 ₫", page);
        Assert.Contains("Giảm giá khai trương", page);
        Assert.Contains($"/sp/{products.SaleTokens[listed]}", page);
        Assert.Equal("image/png", (await anon.GetAsync("/gian-hang/ca-phe-a/qr.png")).Content.Headers.ContentType?.MediaType);

        // The sale page leads back to the storefront and sells at the promotion.
        var path = $"/sp/{products.SaleTokens[listed]}";
        var sale = WebUtility.HtmlDecode(await anon.GetStringAsync(path));
        Assert.Contains("data-cp-sale-store", sale);
        Assert.Contains("data-cp-sale-was", sale);
        Ready(payments);
        var buy = await Post(anon, path, await Token(anon, path), new() { ["Phone"] = "0912345678", ["Quantity"] = "2" });
        Assert.Equal(HttpStatusCode.Redirect, buy.StatusCode);
        Assert.Equal(58_000m, Assert.Single(payments.Orders, o => o.Customer == A).Order.Amount);

        // Turned off: the storefront is gone, the sale page still sells.
        await Post(c, "/products/store", await Token(c, "/products/store"), new() { ["IsOn"] = "false", ["Slug"] = "ca-phe-a" });
        Assert.Equal(HttpStatusCode.NotFound, (await anon.GetAsync("/gian-hang/ca-phe-a")).StatusCode);
        Assert.DoesNotContain("data-cp-sale-store", WebUtility.HtmlDecode(await anon.GetStringAsync(path)));
    }

    [Fact]
    public async Task AnAddressTakenOrInvalidIsRefusedAndViewersCannotChangeIt()
    {
        using var f = Factory("OWNER", out _, out _);
        var stores = (MemoryStorefrontStore)f.Services.GetRequiredService<IStorefrontStore>();
        stores.Stores[B] = Storefront.Default(B, "da-co") with { IsOn = true };
        var c = Client(f);
        var taken = await Post(c, "/products/store", await Token(c, "/products/store"), new() { ["IsOn"] = "true", ["Slug"] = "da-co" });
        Assert.Equal(HttpStatusCode.BadRequest, taken.StatusCode);
        Assert.Contains("đã có gian hàng khác dùng", WebUtility.HtmlDecode(await taken.Content.ReadAsStringAsync()));
        var bad = await Post(c, "/products/store", await Token(c, "/products/store"), new() { ["IsOn"] = "true", ["Slug"] = "Cà Phê" });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.False(stores.Stores.ContainsKey(A));

        using var viewer = Factory("VIEWER", out _, out _);
        var v = Client(viewer);
        Assert.Contains("Chủ doanh nghiệp hoặc quản trị viên", WebUtility.HtmlDecode(await v.GetStringAsync("/products/store")));
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(v, "/products/store", await Token(v, "/products"), new() { ["IsOn"] = "true", ["Slug"] = "abc" })).StatusCode);
    }

    [Fact]
    public async Task APromotionMustBeLowerThanThePrice()
    {
        using var f = Factory("OWNER", out _, out _);
        var c = Client(f);
        var response = await Post(c, "/products/create", await Token(c, "/products/create"),
            new() { ["Name"] = "Gói", ["Price"] = "100000", ["PromoPrice"] = "100000", ["TaxRate"] = "0", ["IsActive"] = "true" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("thấp hơn đơn giá", WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
        Assert.Empty(Store(f).Products);
    }

    [Fact]
    public async Task ExtraPicturesAreKeptRemovedAndShownAsASlide()
    {
        using var f = Factory("OWNER", out _, out _);
        var c = Client(f);
        var token = await Token(c, "/products/create");
        using var form = new MultipartFormDataContent
        {
            { new StringContent(token), "__RequestVerificationToken" }, { new StringContent("Bánh mì"), "Name" }, { new StringContent("20000"), "Price" },
            { new StringContent("0"), "TaxRate" }, { new StringContent("true"), "IsActive" }, { new StringContent("true"), "SalePageOn" },
        };
        form.Add(new ByteArrayContent(Png), "image", "chinh.png");
        form.Add(new ByteArrayContent(Png), "pictures", "1.png");
        form.Add(new ByteArrayContent(Png), "pictures", "2.png");
        Assert.Equal(HttpStatusCode.Redirect, (await c.PostAsync("/products/create", form)).StatusCode);
        var products = Store(f);
        var product = Assert.Single(products.Products).Product;
        Assert.Equal(2, products.Pictures.Count);

        var edit = WebUtility.HtmlDecode(await c.GetStringAsync($"/products/edit/{product.Id}"));
        Assert.Contains("Ảnh phụ (2 / 8)", edit);
        var first = products.Pictures[0].Picture.Id;
        Assert.Equal("image/png", (await c.GetAsync($"/products/picture/{product.Id}?pictureId={first}")).Content.Headers.ContentType?.MediaType);

        var path = $"/sp/{products.SaleTokens[product.Id]}";
        var anon = Client(f);
        var sale = WebUtility.HtmlDecode(await anon.GetStringAsync(path));
        Assert.Contains("data-cp-slider", sale);
        Assert.Equal(3, Regex.Matches(sale, "data-cp-sale-picture").Count);               // the main picture and both extras
        Assert.Equal("image/png", (await anon.GetAsync($"{path}/image/{first}")).Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.NotFound, (await anon.GetAsync($"{path}/image/{Guid.NewGuid()}")).StatusCode);

        // Removing one picture; more than the limit is refused.
        var token2 = await Token(c, $"/products/edit/{product.Id}");
        using var remove = new MultipartFormDataContent
        {
            { new StringContent(token2), "__RequestVerificationToken" }, { new StringContent("Bánh mì"), "Name" }, { new StringContent("20000"), "Price" },
            { new StringContent("0"), "TaxRate" }, { new StringContent("true"), "IsActive" }, { new StringContent("true"), "SalePageOn" }, { new StringContent(first.ToString()), "removePictures" },
        };
        Assert.Equal(HttpStatusCode.Redirect, (await c.PostAsync($"/products/edit/{product.Id}", remove)).StatusCode);
        Assert.Single(products.Pictures);
        using var tooMany = new MultipartFormDataContent
        {
            { new StringContent(await Token(c, $"/products/edit/{product.Id}")), "__RequestVerificationToken" }, { new StringContent("Bánh mì"), "Name" }, { new StringContent("20000"), "Price" },
            { new StringContent("0"), "TaxRate" }, { new StringContent("true"), "IsActive" },
        };
        for (var n = 0; n < 8; n++) tooMany.Add(new ByteArrayContent(Png), "pictures", $"{n}.png");
        var refused = await c.PostAsync($"/products/edit/{product.Id}", tooMany);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("tối đa 8 ảnh phụ", WebUtility.HtmlDecode(await refused.Content.ReadAsStringAsync()));
        Assert.Single(products.Pictures);
    }

    [Fact]
    public async Task ProductsAreGroupedAndQuoteOnlyServicesShowTheContact()
    {
        using var f = Factory("OWNER", out var payments, out _);
        var c = Client(f);
        await SaveProduct(c, "Kế toán trọn gói", "0", new() { ["ShowInStore"] = "true", ["GroupName"] = "Kế toán – thuế", ["StoreSort"] = "20" });
        var priced = await SaveProduct(c, "Gói Cơ bản", "2500000", new() { ["ShowInStore"] = "true", ["GroupName"] = "Gói Hóa đơn tự động", ["StoreSort"] = "10" });
        await SaveProduct(c, "Quà tặng", "50000", new() { ["ShowInStore"] = "true" });   // no group: last
        var products = Store(f);
        var quote = Assert.Single(products.Products, p => p.Product.Name == "Kế toán trọn gói").Product;
        Assert.Equal(("Kế toán – thuế", 20, true), (quote.GroupName, quote.StoreSort, quote.IsQuote));
        Assert.Contains("Gói Hóa đơn tự động", WebUtility.HtmlDecode(await c.GetStringAsync($"/products/edit/{priced}")));   // offered in the group list
        Assert.Contains("Liên hệ báo giá", WebUtility.HtmlDecode(await c.GetStringAsync("/products")));

        await Post(c, "/products/store", await Token(c, "/products/store"), new() { ["IsOn"] = "true", ["Slug"] = "cong-ty-a", ["Hotline"] = "0917 771 682" });
        var anon = Client(f);
        var page = WebUtility.HtmlDecode(await anon.GetStringAsync("/gian-hang/cong-ty-a"));
        Assert.Contains("data-cp-store-groups", page);
        var hd = page.IndexOf("data-cp-store-group=\"Gói Hóa đơn tự động\"", StringComparison.Ordinal);
        var kt = page.IndexOf("data-cp-store-group=\"Kế toán – thuế\"", StringComparison.Ordinal);
        var other = page.IndexOf("data-cp-store-group=\"khac\"", StringComparison.Ordinal);
        Assert.True(hd > 0 && hd < kt && kt < other, "groups follow the order of their first product, no group last");
        Assert.Contains("data-cp-store-quote", page);
        Assert.Contains("Liên hệ tư vấn", page);

        // The quote-only sale page shows the contact, no buyer form, and refuses an order.
        var path = $"/sp/{products.SaleTokens[quote.Id]}";
        var sale = WebUtility.HtmlDecode(await anon.GetStringAsync(path));
        Assert.Contains("data-cp-sale-contact", sale);
        Assert.Contains("tel:0917771682", sale);
        Assert.Contains("https://zalo.me/0917771682", sale);
        Assert.DoesNotContain("data-cp-sale-form", sale);
        Ready(payments);
        var token = await Token(anon, $"/sp/{products.SaleTokens[priced]}");
        var buy = await Post(anon, path, token, new() { ["Phone"] = "0912345678", ["Quantity"] = "1" });
        Assert.Equal(HttpStatusCode.Redirect, buy.StatusCode);
        Assert.Empty(payments.Orders);
    }

    private static SafeCustomerProductsTests.MemoryProductStore Store(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> f) =>
        (SafeCustomerProductsTests.MemoryProductStore)f.Services.GetRequiredService<IProductStore>();

    private static void Ready(MemoryPaymentStore store)
    {
        store.Merchants[A] = 9001;
        store.Banks.Add((A, Bank("970418", BankStatus.Active, TAPortal.Integrations.Tingee.TingeeAccountTypes.Business) with { VaAccountNumber = "TINGEE8888" }));
    }

    private static async Task<Guid> SaveProduct(HttpClient c, string name, string price, Dictionary<string, string> extra)
    {
        var data = new Dictionary<string, string> { ["Name"] = name, ["Price"] = price, ["TaxRate"] = "8", ["PriceIncludesTax"] = "true", ["IsActive"] = "true" };
        foreach (var (k, v) in extra) data[k] = v;
        var response = await Post(c, "/products/create", await Token(c, "/products/create"), data);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return Guid.Parse(Regex.Match(response.Headers.Location?.OriginalString ?? "", "[0-9a-f-]{36}").Value is { Length: > 0 } id ? id : Guid.Empty.ToString());
    }

    public sealed class MemoryStorefrontStore(SafeCustomerProductsTests.MemoryProductStore products) : IStorefrontStore
    {
        public Dictionary<Guid, Storefront> Stores { get; } = [];
        public Dictionary<Guid, LogoImage> Banners { get; } = [];

        public Task<Storefront> GetAsync(Guid customerId, string companyName)
        {
            if (Stores.TryGetValue(customerId, out var s)) return Task.FromResult(s with { BannerAt = Banners.TryGetValue(customerId, out var b) ? b.UpdatedAt : null });
            var slug = StoreSlug.From(companyName);
            for (var n = 2; Stores.Values.Any(x => x.Slug == slug); n++) slug = $"{StoreSlug.From(companyName)}-{n}";
            return Task.FromResult(Storefront.Default(customerId, slug));
        }

        public Task<bool> SaveAsync(Storefront store, Guid actor)
        {
            if (Stores.Values.Any(x => x.Slug == store.Slug && x.CustomerId != store.CustomerId)) return Task.FromResult(false);
            Stores[store.CustomerId] = store;
            return Task.FromResult(true);
        }

        public Task SaveBannerAsync(Guid customerId, LogoImage banner, Guid actor) { Banners[customerId] = banner; return Task.CompletedTask; }
        public Task RemoveBannerAsync(Guid customerId, Guid actor) { Banners.Remove(customerId); return Task.CompletedTask; }
        public Task<LogoImage?> BannerAsync(Guid customerId) => Task.FromResult(Banners.TryGetValue(customerId, out var b) ? b : null);

        public async Task<PublicStore?> PublicAsync(string slug)
        {
            if (Stores.Values.FirstOrDefault(x => x.Slug == slug && x.IsOn) is not { } store) return null;
            var seller = new StoreSeller(store.CustomerId, store.CustomerId == A ? "Công ty A" : "Công ty B", "0101234567", "0901234567", null, "1 Phố Huế, Hà Nội", null);
            var list = (await products.ProductsAsync(store.CustomerId)).Where(p => p.IsActive && p.ShowInStore && p.SalePageOn && p.SaleToken is not null)
                .OrderBy(p => p.StoreSort).ThenBy(p => p.Name, StringComparer.CurrentCulture).ToList();
            return new PublicStore(store with { BannerAt = Banners.TryGetValue(store.CustomerId, out var b) ? b.UpdatedAt : null }, seller, list);
        }

        public Task<string?> OpenSlugAsync(Guid customerId) =>
            Task.FromResult(Stores.TryGetValue(customerId, out var s) && s.IsOn ? s.Slug : null);

        public Task<StoreContact?> ContactAsync(Guid customerId) =>
            Task.FromResult<StoreContact?>(new(Stores.TryGetValue(customerId, out var s) && s.Hotline is not null ? s.Hotline : "0901234567", null));
    }
}
