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
