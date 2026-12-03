using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using TACustomerPortal.Web.Services;
using TAPortal.Integrations.Billing;
using TAPortal.Integrations.Notifications;
using TAPortal.Integrations.Tingee;
using Xunit;

namespace TACustomerPortal.Tests;

// SERVICE-PACKAGES phase 6 (operator 2026-12-03): signed webhooks with retries, API keys, the order API.
public sealed class SafeServiceIntegrationTests
{
    private static readonly Guid A = SafeCustomerPaymentsTests.A;

    [Fact]
    public void WebhookSignaturesAndUrlsFollowTheRules()
    {
        var secret = CustomerWebhookRules.NewSecret();
        Assert.StartsWith("whsec_", secret);
        var body = "{\"id\":\"tx:1\"}";
        var expected = "sha256=" + Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes("1700000000." + body))).ToLowerInvariant();
        Assert.Equal(expected, CustomerWebhookRules.Signature(secret, "1700000000", body));
        Assert.True(CustomerWebhookRules.IsValidUrl("https://shop.example/hook"));
        Assert.False(CustomerWebhookRules.IsValidUrl("http://shop.example/hook"));
        Assert.False(CustomerWebhookRules.IsValidUrl("https://user:pw@shop.example/hook"));
        var now = new DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc);
        Assert.Equal(now.AddMinutes(1), CustomerWebhookRules.NextAttemptUtc(now, 1));
        Assert.Equal(now.AddMinutes(8), CustomerWebhookRules.NextAttemptUtc(now, 4));
        using var json = JsonDocument.Parse(CustomerWebhookRules.Payload("tx:5", "order.paid", now, Guid.NewGuid(), "DH1", 100, 100, "PAID", 5, "FT1", 100, "DH1", "VQR1", now));
        Assert.Equal("order.paid", json.RootElement.GetProperty("type").GetString());
        Assert.Equal("DH1", json.RootElement.GetProperty("data").GetProperty("order").GetProperty("orderNo").GetString());
    }

    [Fact]
    public async Task DeliveriesAreSignedRetriedAndNeverSentToPrivateHosts()
    {
        var store = new MemoryWebhooks();
        var protector = new PlainProtector();
        var secret = "whsec_test";
        store.Due.Add(new(1, A, "https://shop.example/hook", protector.Protect(new Dictionary<string, string> { ["secret"] = secret }), "tx:1", "order.paid", "{\"a\":1}", 0));
        store.Due.Add(new(2, A, "https://shop.example/hook", protector.Protect(new Dictionary<string, string> { ["secret"] = secret }), "tx:2", "order.payment", "{\"a\":2}", 7));
        store.Due.Add(new(3, A, "https://internal.local/hook", protector.Protect(new Dictionary<string, string> { ["secret"] = secret }), "tx:3", "order.payment", "{\"a\":3}", 0));
        var seen = new List<HttpRequestMessage>();
        var dispatcher = new CustomerWebhookDispatcher(store, protector, TimeProvider.System, NullLogger<CustomerWebhookDispatcher>.Instance)
        {
            PublicHost = (host, _) => Task.FromResult(host != "internal.local"),
            Send = (request, _) =>
            {
                seen.Add(request);
                return Task.FromResult(new HttpResponseMessage(request.Headers.GetValues(CustomerWebhookRules.IdHeader).Single() == "tx:1" ? HttpStatusCode.OK : HttpStatusCode.InternalServerError));
            }
        };
        Assert.Equal(1, await dispatcher.RunOnceAsync());
        Assert.Equal(2, seen.Count);   // the private host is never called
        var first = seen[0];
        var ts = first.Headers.GetValues(CustomerWebhookRules.TimestampHeader).Single();
        Assert.Equal(CustomerWebhookRules.Signature(secret, ts, "{\"a\":1}"), first.Headers.GetValues(CustomerWebhookRules.SignatureHeader).Single());
        Assert.Equal((true, (DateTime?)null), (store.Marks[1].Sent, store.Marks[1].Next));
        Assert.Equal((false, (DateTime?)null), (store.Marks[2].Sent, store.Marks[2].Next));   // 8th attempt failed: FAILED
        Assert.False(store.Marks[3].Sent);
        Assert.NotNull(store.Marks[3].Next);
    }

    [Fact]
    public async Task TheApiNeedsAValidKeyOfAPlanWithApi()
    {
        var keys = new MemoryKeys();
        using var f = With(SafeCustomerPaymentsTests.Factory("OWNER", out _, out _), keys);
        var c = f.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") });
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/v1/orders")).StatusCode);
        c.DefaultRequestHeaders.Add(ApiKeyRules.Header, "hdtd_nofeature");
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/orders")).StatusCode);
    }

    [Fact]
    public async Task TheApiCreatesAnOrderWithItsQrAndReadsItBack()
    {
        var keys = new MemoryKeys();
        using var f = With(SafeCustomerPaymentsTests.Factory("OWNER", out var store, out var tingee), keys);
        store.Merchants[A] = 9001;
        var bank = SafeCustomerPaymentsTests.Bank("970418", BankStatus.Active, TingeeAccountTypes.Business) with { VaAccountNumber = "TINGEE8888" };
        store.Banks.Add((A, bank));
        var c = f.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") });
        c.DefaultRequestHeaders.Add(ApiKeyRules.Header, "hdtd_ok");

        var bad = await c.PostAsJsonAsync("/api/v1/orders", new { lines = Array.Empty<object>() });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);

        var response = await c.PostAsJsonAsync("/api/v1/orders", new { description = "Đơn API", qrExpireMinutes = 60, lines = new[] { new { itemName = "Phí dịch vụ", quantity = 2, unitPrice = 100000, taxRate = "10" } } });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var created = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var orderNo = created.RootElement.GetProperty("orderNo").GetString()!;
        Assert.Equal(220_000, created.RootElement.GetProperty("amount").GetDecimal());
        Assert.False(string.IsNullOrEmpty(created.RootElement.GetProperty("qr").GetString()));
        Assert.Single(tingee.DynamicQrRequests);

        using var read = JsonDocument.Parse(await c.GetStringAsync($"/api/v1/orders/{orderNo}"));
        Assert.Equal(orderNo, read.RootElement.GetProperty("orderNo").GetString());
        using var list = JsonDocument.Parse(await c.GetStringAsync("/api/v1/orders?take=10"));
        Assert.Equal(1, list.RootElement.GetProperty("data").GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/api/v1/orders/KHONGCO")).StatusCode);
    }

    [Fact]
    public async Task OnlyTheOwnerOpensIntegrationsAndLockedFeaturesSaySo()
    {
        using (var f = With(SafeCustomerPaymentsTests.Factory("OWNER", out _, out _), new MemoryKeys { Feature = false }, new MemoryWebhooks { Feature = false }))
        {
            var html = WebUtility.HtmlDecode(await SafeCustomerPaymentsTests.Client(f).GetStringAsync("/integrations"));
            Assert.Contains("data-int-webhook-locked", html);
            Assert.Contains("data-int-api-locked", html);
        }
        using (var f = With(SafeCustomerPaymentsTests.Factory("OWNER", out _, out _), new MemoryKeys(), new MemoryWebhooks()))
        {
            var html = WebUtility.HtmlDecode(await SafeCustomerPaymentsTests.Client(f).GetStringAsync("/integrations"));
            Assert.Contains("action=\"/Integrations/SaveWebhook\"", html, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("data-int-doc", html);
        }
        using (var f = With(SafeCustomerPaymentsTests.Factory("ADMIN", out _, out _), new MemoryKeys(), new MemoryWebhooks()))
            Assert.Equal(HttpStatusCode.Forbidden, (await SafeCustomerPaymentsTests.Client(f).GetAsync("/integrations")).StatusCode);
    }

    // ---- follow-ups (operator 2026-12-03): collections over the API and webhooks, buyers, the public reference ----
    [Fact]
    public async Task TheApiCollectsSeveralOrdersOfOneBuyerWithOneQr()
    {
        var keys = new MemoryKeys();
        using var f = With(SafeCustomerPaymentsTests.Factory("OWNER", out var store, out var tingee), keys);
        store.Merchants[A] = 9001;
        store.Banks.Add((A, SafeCustomerPaymentsTests.Bank("970418", BankStatus.Active, TingeeAccountTypes.Business) with { VaAccountNumber = "VA9" }));
        var buyer = new Contact(Guid.NewGuid(), "KH001", "Nhà hàng Sen", null, null, null, null, null, null, true);
        var other = new Contact(Guid.NewGuid(), "KH002", "Quán Mai", null, null, null, null, null, null, true);
        store.Contacts.AddRange([(A, buyer), (A, other)]);
        Order Unpaid(string no, Guid contact, decimal amount) => new(Guid.NewGuid(), no, contact, null, null, null, amount, 0, OrderStatus.Awaiting, null, null, null, null,
            1440, DateTime.UtcNow.AddDays(1), true, OrderInvoiceStatus.None, null, DateTime.UtcNow.AddDays(-1), [OrderMath.Line(1, "Hàng", null, 1, amount, "0")]);
        store.Orders.AddRange([(A, Unpaid("DH-1", buyer.Id, 300_000)), (A, Unpaid("DH-2", buyer.Id, 200_000)), (A, Unpaid("DH-3", other.Id, 100_000))]);
        var c = f.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") });
        c.DefaultRequestHeaders.Add(ApiKeyRules.Header, "hdtd_ok");

        using (var contacts = JsonDocument.Parse(await c.GetStringAsync("/api/v1/contacts?q=sen")))
            Assert.Equal("KH001", contacts.RootElement.GetProperty("data").EnumerateArray().Single().GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsJsonAsync("/api/v1/collections", new { orders = new[] { "DH-1", "DH-3" } })).StatusCode);   // two buyers
        Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsJsonAsync("/api/v1/collections", new { orders = new[] { "DH-9" } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/v1/collections", new { orders = new[] { "DH-1" }, amount = 300_001 })).StatusCode);

        var response = await c.PostAsJsonAsync("/api/v1/collections", new { orders = new[] { "DH-2", "dh-1" }, description = "Công nợ" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var created = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var no = created.RootElement.GetProperty("collectionNo").GetString()!;
        Assert.Equal(500_000, created.RootElement.GetProperty("amount").GetDecimal());
        Assert.Equal(["DH-2", "DH-1"], created.RootElement.GetProperty("orders").EnumerateArray().Select(o => o.GetProperty("orderNo").GetString()));
        Assert.Equal(500_000m, tingee.DynamicQrRequests.Single().Amount);
        // An order already in an open collection is refused; the collection reads back by number and in the list.
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsJsonAsync("/api/v1/collections", new { orders = new[] { "DH-1" } })).StatusCode);
        using (var read = JsonDocument.Parse(await c.GetStringAsync($"/api/v1/collections/{no}")))
            Assert.Equal(buyer.Id, read.RootElement.GetProperty("contactId").GetGuid());
        using (var list = JsonDocument.Parse(await c.GetStringAsync("/api/v1/collections")))
            Assert.Equal(1, list.RootElement.GetProperty("data").GetArrayLength());

        // An order may name its buyer; an unknown buyer is refused.
        var bad = await c.PostAsJsonAsync("/api/v1/orders", new { contactId = Guid.NewGuid(), lines = new[] { new { itemName = "A", unitPrice = 1000 } } });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        var ok = await c.PostAsJsonAsync("/api/v1/orders", new { contactId = buyer.Id, lines = new[] { new { itemName = "A", unitPrice = 1000 } } });
        using var order = JsonDocument.Parse(await ok.Content.ReadAsStringAsync());
        Assert.Equal(buyer.Id, order.RootElement.GetProperty("contactId").GetGuid());
    }

    [Fact]
    public void ACollectionPaymentWebhookCarriesTheSplit()
    {
        var now = new DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc);
        using var json = JsonDocument.Parse(CustomerWebhookRules.CollectionPayload("tx:9", "collection.paid", now, Guid.NewGuid(), "TT-1", 500, 500,
            [new(Guid.NewGuid(), "DH-2", 200, 200, "PAID"), new(Guid.NewGuid(), "DH-1", 300, 300, "PAID")], 9, "FT9", 500, "TT-1", "VA9", now));
        var data = json.RootElement.GetProperty("data");
        Assert.Equal("PAID", data.GetProperty("collection").GetProperty("status").GetString());
        Assert.Equal(2, data.GetProperty("orders").GetArrayLength());
        Assert.Equal(500, data.GetProperty("transaction").GetProperty("amount").GetDecimal());
        var store = File.ReadAllText(Path.Combine(Root(), "src", "TAPortal.Integrations", "Billing", "CustomerWebhooks.cs"));
        Assert.Contains("JOIN dbo.PaymentCollections pc ON pc.Id=t.CollectionId AND pc.CustomerId=t.CustomerId", store);
        Assert.Contains("\"collection.paid\" : \"collection.payment\"", store);
    }

    [Fact]
    public async Task TheApiReferenceIsPublicAndCoversEveryEndpointAndEvent()
    {
        using var f = SafeCustomerPaymentsTests.Factory("OWNER", out _, out _);
        var anonymous = f.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") });
        var response = await anonymous.GetAsync("/tai-lieu-api");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        foreach (var text in new[] { "https://localhost/api/v1/orders", "/api/v1/collections", "/api/v1/contacts", "order.paid", "order.payment", "collection.paid",
            "collection.payment", CustomerWebhookRules.SignatureHeader, CustomerWebhookRules.TimestampHeader, CustomerWebhookRules.IdHeader, "429", "hash_hmac", "timingSafeEqual" })
            Assert.Contains(text, html);
        Assert.Contains("Sản phẩm của Tư vấn giải pháp T.A", html);   // the maker line of pages reachable without signing in
        // The signed-in Integrations page links to it.
        using var g = With(SafeCustomerPaymentsTests.Factory("OWNER", out _, out _), new MemoryKeys(), new MemoryWebhooks());
        Assert.Contains("data-int-doc-link", await SafeCustomerPaymentsTests.Client(g).GetStringAsync("/integrations"));
    }

    [Fact]
    public void TemporaryPasswordsGoByZaloAndEmailAndShowOnlyWhenNeitherWorked()
    {
        Assert.Equal("qua Zalo tới 0901 và email a@b.vn", TACustomerPortal.Web.Controllers.TeamController.Channels("0901", true, "a@b.vn", true));
        Assert.Equal("qua email a@b.vn", TACustomerPortal.Web.Controllers.TeamController.Channels("0901", false, "a@b.vn", true));
        Assert.Null(TACustomerPortal.Web.Controllers.TeamController.Channels("0901", false, null, false));
        var mail = TAPortal.Shared.PortalEmailRenderer.Render(TAPortal.Shared.PortalEmailTemplates.TeamMemberAdded, null, null, new Dictionary<string, string>
        {
            ["NguoiLienHe"] = "Bình", ["NguoiThem"] = "An", ["TenKhachHang"] = "Công ty A", ["DiaChiDangNhap"] = "https://x.vn/account/login", ["TenDangNhap"] = "binh", ["MatKhau"] = "Pw#123456"
        }, "https://x.vn");
        Assert.Contains("Pw#123456", mail.TextBody);
        Assert.Contains("binh", mail.HtmlBody);
        Assert.DoesNotContain(TAPortal.Shared.PortalEmailTemplates.TeamMemberAdded, TAPortal.Shared.PortalEmailTemplates.All);   // code not allowed in dbo.PortalContent
        var controller = File.ReadAllText(Path.Combine(Root(), "src", "TACustomerPortal.Web", "Controllers", "TeamController.cs"));
        Assert.Contains("if (sent is null) { TempData[\"TeamPassword\"]", controller);
    }

    [Fact]
    public void AdminMovesAWorkspaceOnlyWhenNothingIsLeftOpen()
    {
        var w = Guid.NewGuid();
        var account = Guid.NewGuid();
        TAPortal.Shared.ServiceLinkState S(bool linked = false, int own = 0, int plans = 0, bool unlimited = false, int debt = 0, bool target = true, Guid? id = null, bool targetWs = false) =>
            new(true, linked, own, plans, unlimited, debt, target, target ? id ?? account : null, targetWs);
        Assert.Equal(TAPortal.Shared.ServiceLinkOutcome.Done, TAPortal.Shared.ServiceLinkRules.CheckLink(w, S()));
        Assert.Equal(TAPortal.Shared.ServiceLinkOutcome.AccountNotFound, TAPortal.Shared.ServiceLinkRules.CheckLink(w, S(target: false)));
        Assert.Equal(TAPortal.Shared.ServiceLinkOutcome.SameCustomer, TAPortal.Shared.ServiceLinkRules.CheckLink(w, S(id: w)));
        Assert.Equal(TAPortal.Shared.ServiceLinkOutcome.TargetIsWorkspace, TAPortal.Shared.ServiceLinkRules.CheckLink(w, S(targetWs: true)));
        Assert.Equal(TAPortal.Shared.ServiceLinkOutcome.AlreadyLinked, TAPortal.Shared.ServiceLinkRules.CheckLink(w, S(linked: true)));
        Assert.Equal(TAPortal.Shared.ServiceLinkOutcome.HasWorkspaces, TAPortal.Shared.ServiceLinkRules.CheckLink(w, S(own: 1)));
        Assert.Equal(TAPortal.Shared.ServiceLinkOutcome.HasPlan, TAPortal.Shared.ServiceLinkRules.CheckLink(w, S(plans: 1)));
        Assert.Equal(TAPortal.Shared.ServiceLinkOutcome.Unlimited, TAPortal.Shared.ServiceLinkRules.CheckLink(w, S(unlimited: true)));
        Assert.Equal(TAPortal.Shared.ServiceLinkOutcome.HasDebt, TAPortal.Shared.ServiceLinkRules.CheckLink(w, S(debt: 2)));
        Assert.Equal(TAPortal.Shared.ServiceLinkOutcome.NotLinked, TAPortal.Shared.ServiceLinkRules.CheckUnlink(S()));
        Assert.Equal(TAPortal.Shared.ServiceLinkOutcome.HasDebt, TAPortal.Shared.ServiceLinkRules.CheckUnlink(S(linked: true, debt: 1)));
        Assert.Equal(TAPortal.Shared.ServiceLinkOutcome.Done, TAPortal.Shared.ServiceLinkRules.CheckUnlink(S(linked: true)));
        var view = File.ReadAllText(Path.Combine(Root(), "src", "TAPortal.Web", "Views", "Customers", "ServicePackages.cshtml"));
        Assert.Contains("asp-action=\"LinkServiceAccount\"", view);
        Assert.Contains("asp-action=\"UnlinkServiceAccount\"", view);
        var sql = File.ReadAllText(Path.Combine(Root(), "src", "TAPortal.Shared", "ServiceAccountLinks.cs"));
        Assert.Contains("WITH (UPDLOCK,HOLDLOCK)", sql);
        Assert.Contains("CUSTOMER_SERVICE_ACCOUNT_LINKED", sql);
    }

    [Fact]
    public void ThePackagePriceIsThePriceOfTheProductSellingIt()
    {
        // Operator 2026-12-03 ("Cho đồng bộ"): the Zalo OA menu and the sale page read the product, so saving the package or
        // linking the product copies the package price (VAT included) onto it.
        var store = File.ReadAllText(Path.Combine(Root(), "src", "TAPortal.Shared", "ServicePackages.cs"));
        Assert.Contains("UPDATE p SET Price=s.Price,PriceIncludesTax=1", store);
        Assert.Contains("WHERE s.Id=@pkg AND (p.Price<>s.Price OR p.PriceIncludesTax=0)", store);
        var save = store[store.IndexOf("Id)> SavePackageAsync(Guid? id", StringComparison.Ordinal)..store.IndexOf("public async Task<ServicePackageSaveOutcome> SetPackageActiveAsync", StringComparison.Ordinal)];
        Assert.Contains("SyncSaleProductPriceAsync(cn, tx, target, actor)", save);
        var link = store[store.IndexOf("public async Task<bool> SetSaleProductAsync(Guid packageId", StringComparison.Ordinal)..store.IndexOf("SyncSaleProductPriceSql", StringComparison.Ordinal)];
        Assert.Contains("productId is null ? 0 : await SyncSaleProductPriceAsync(cn, tx, packageId, actor)", link);
        var view = File.ReadAllText(Path.Combine(Root(), "src", "TAPortal.Web", "Views", "ServicePackages", "Edit.cshtml"));
        Assert.Contains("data-sp-price-sync", view);
    }

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "TAPortal.sln"))) dir = dir.Parent;
        return dir!.FullName;
    }

    private static WebApplicationFactory<Program> With(WebApplicationFactory<Program> f, MemoryKeys keys, MemoryWebhooks? hooks = null) =>
        f.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        {
            s.RemoveAll<IApiKeyStore>();
            s.AddSingleton<IApiKeyStore>(keys);
            s.RemoveAll<ICustomerWebhookStore>();
            s.AddSingleton<ICustomerWebhookStore>(hooks ?? new MemoryWebhooks());
        }));

    private sealed class PlainProtector : ISecretProtector
    {
        public byte[] Protect(IReadOnlyDictionary<string, string> secrets) => JsonSerializer.SerializeToUtf8Bytes(secrets);
        public Dictionary<string, string> Unprotect(byte[]? data) => data is null ? [] : JsonSerializer.Deserialize<Dictionary<string, string>>(data)!;
    }

    public sealed class MemoryKeys : IApiKeyStore
    {
        public bool Feature { get; init; } = true;
        public Task<bool> HasFeatureAsync(Guid customerId) => Task.FromResult(Feature);
        public Task<IReadOnlyList<ApiKeyInfo>> KeysAsync(Guid customerId) => Task.FromResult<IReadOnlyList<ApiKeyInfo>>([]);
        public Task<(Guid Id, string Key)> CreateAsync(Guid customerId, string name, Guid actor) => Task.FromResult((Guid.NewGuid(), "hdtd_new"));
        public Task<bool> RevokeAsync(Guid customerId, Guid id, Guid actor) => Task.FromResult(true);
        public Task<(ApiAuthResult Result, ApiCaller? Caller)> AuthenticateAsync(string? key) => Task.FromResult(key switch
        {
            "hdtd_ok" => (ApiAuthResult.Ok, (ApiCaller?)new ApiCaller(A, Guid.NewGuid(), SafeCustomerPaymentsTests.UserId)),
            "hdtd_nofeature" => (ApiAuthResult.NoFeature, (ApiCaller?)null),
            _ => (ApiAuthResult.Invalid, (ApiCaller?)null)
        });
    }

    public sealed class MemoryWebhooks : ICustomerWebhookStore
    {
        public bool Feature { get; init; } = true;
        public List<PendingWebhookDelivery> Due { get; } = [];
        public Dictionary<long, (bool Sent, int? Code, string? Error, DateTime? Next)> Marks { get; } = [];
        public Task<bool> HasFeatureAsync(Guid customerId, CancellationToken ct = default) => Task.FromResult(Feature);
        public Task<CustomerWebhookSettings?> GetAsync(Guid customerId, CancellationToken ct = default) => Task.FromResult<CustomerWebhookSettings?>(null);
        public Task<string?> SaveAsync(Guid customerId, string url, bool enabled, bool newSecret, Guid actor, CancellationToken ct = default) => Task.FromResult<string?>("whsec_x");
        public Task<IReadOnlyList<CustomerWebhookDelivery>> DeliveriesAsync(Guid customerId, int take = 30, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<CustomerWebhookDelivery>>([]);
        public Task<int> PlanAsync(int max, CancellationToken ct = default) => Task.FromResult(0);
        public Task<IReadOnlyList<PendingWebhookDelivery>> DueAsync(int max, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<PendingWebhookDelivery>>(Due.ToList());
        public Task MarkAsync(long id, bool sent, int? statusCode, string? error, DateTime? nextAttemptUtc, CancellationToken ct = default)
        {
            Marks[id] = (sent, statusCode, error, nextAttemptUtc);
            return Task.CompletedTask;
        }
    }
}
