extern alias admin;

using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TACustomerPortal.Web.Services;
using TAPortal.Shared;

namespace TACustomerPortal.Tests;

// Checkpoint 10 release regression (AUD-39 + endpoint inventory). No SQL.
public sealed class SafeReleaseRegressionTests
{
    private static WebApplicationFactory<admin::Program> Admin() =>
        new WebApplicationFactory<admin::Program>().WithWebHostBuilder(b => b.UseEnvironment("Production")
            .ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?> { ["Database:ConnectionString"] = "INVALID: tests must never use SQL" }))
            .ConfigureTestServices(s => s.AddDataProtection().UseEphemeralDataProtectionProvider()));

    private static WebApplicationFactory<Program> Customer() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.UseEnvironment("Production")
            .ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?> { ["Database:ConnectionString"] = "INVALID: tests must never use SQL", ["DataProtection:KeyPath"] = "" }))
            .ConfigureTestServices(s => { s.RemoveAll<ICustomerStore>(); s.AddSingleton<ICustomerStore>(new EmptyStore()); s.AddDataProtection().UseEphemeralDataProtectionProvider(); }));

    private static HttpClient Client<T>(WebApplicationFactory<T> f) where T : class =>
        f.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") });

    // The Admin site allows the microphone on its own origin (speech-to-text buttons, Công việc); every other header is shared.
    private static void AssertSecurityHeaders(HttpResponseMessage r, bool admin = false)
    {
        foreach (var (name, value) in SecurityHeaders.Values)
        {
            var expected = admin && name == "Permissions-Policy" ? admin::TAPortal.Web.Services.AdminHeaders.PermissionsPolicy : value;
            Assert.True(r.Headers.TryGetValues(name, out var v) && v.Single() == expected, $"{r.RequestMessage!.RequestUri} missing {name}");
        }
    }

    [Theory]
    [InlineData("/account/login", HttpStatusCode.OK)]
    [InlineData("/users", HttpStatusCode.Redirect)]
    [InlineData("/account/accessdenied", HttpStatusCode.OK)]
    [InlineData("/css/ta-design.css", HttpStatusCode.OK)]
    [InlineData("/does-not-exist", HttpStatusCode.NotFound)]
    public async Task AdminSendsSecurityHeadersOnEveryResponseType(string path, HttpStatusCode expected)
    {
        using var f = Admin();
        var r = await Client(f).GetAsync(path);
        Assert.Equal(expected, r.StatusCode);
        AssertSecurityHeaders(r, admin: true);
    }

    [Theory]
    [InlineData("/account/login", HttpStatusCode.OK)]
    [InlineData("/", HttpStatusCode.Redirect)]
    [InlineData("/account/access-denied", HttpStatusCode.Forbidden)]
    [InlineData("/css/customer.css", HttpStatusCode.OK)]
    public async Task CustomerPortalSendsSecurityHeadersOnEveryResponseType(string path, HttpStatusCode expected)
    {
        using var f = Customer();
        var r = await Client(f).GetAsync(path);
        Assert.Equal(expected, r.StatusCode);
        AssertSecurityHeaders(r);
    }

    [Fact]
    public async Task SecurityHeadersDoNotWeakenNoStoreOrStaticCaching()
    {
        using var f = Admin();
        using var c = Client(f);
        Assert.True((await c.GetAsync("/account/login")).Headers.CacheControl!.NoStore);
        Assert.False((await c.GetAsync("/css/ta-design.css")).Headers.CacheControl?.NoStore ?? false);
    }

    // Every MVC action must require authentication/authorization unless it is on the reviewed anonymous list.
    [Fact]
    public void AdminEndpointInventoryHasOnlyReviewedAnonymousActions()
    {
        using var f = Admin();
        var anonymous = Inventory(f.Services).Where(e => e.Anonymous).Select(e => e.Name).ToHashSet();
        Assert.Equal(new HashSet<string> { "Account.Login:GET", "Account.Login:POST", "Account.AccessDenied:ANY", "Home.Error:ANY",
            // Sign-in captcha picture (LOGIN-CAPTCHA, operator 2026-12-07; reviewed: draws a random picture, its answer only in a
            // protected cookie for the sign-in path, accepted once; no data read).
            "Account.Captcha:GET",
            // Web app manifest (operator 2026-11-16; reviewed: static JSON, no data; browsers fetch it without cookies).
            "Push.Manifest:GET" }, anonymous);
        Assert.All(Inventory(f.Services).Where(e => !e.Anonymous), e => Assert.True(e.Protected, $"{e.Name} has no authorization metadata"));
        Assert.All(Inventory(f.Services).Where(e => e.Name.EndsWith(":POST") && e.Name != "Account.Login:POST"), e => Assert.True(e.Protected, e.Name));
    }

    [Fact]
    public void CustomerEndpointInventoryHasOnlyReviewedAnonymousActions()
    {
        using var f = Customer();
        var endpoints = Inventory(f.Services);
        var anonymous = endpoints.Where(e => e.Anonymous).Select(e => e.Name).ToHashSet();
        Assert.Equal(new HashSet<string> { "Account.Login:GET", "Account.Login:POST", "Account.AccessDenied:GET", "Account.Error:ANY",
            // Sign-in captcha picture (LOGIN-CAPTCHA, operator 2026-12-07; reviewed: rate-limited, random picture, its answer only in a
            // protected cookie for the sign-in path, accepted once; no data read).
            "Account.Captcha:GET",
            // Password recovery by email (reviewed: no enumeration, rate-limited, one-time hashed tokens).
            "Account.ForgotPassword:GET", "Account.ForgotPassword:POST", "Account.ResetPassword:GET", "Account.ResetPassword:POST",
            // Self sign-up (operator 2026-11-06; reviewed: antiforgery, rate-limited, unique tax code/email checked under locks)
            // and the public tax code lookup that fills it (rate-limited, sends only the tax code out).
            "Account.Register:GET", "Account.Register:POST", "Account.TaxLookup:GET", "Account.UsernameCheck:GET", "Account.ZaloCheck:GET",
            // Operator 2026-11-12: the page after a sign-up (only shows the email just used, from TempData) and the terms of service.
            "Account.RegisterDone:GET", "Account.Terms:GET",
            // Public payment page of one order (operator 2026-11-06; reviewed: opened only by a random 32-character token,
            // rate-limited, antiforgery on the invoice details form, which only writes that order's tax code and invoice name).
            "Pay.Index:GET", "Pay.Status:GET", "Pay.Logo:GET", "Pay.QrPng:GET", "Pay.CardPng:GET", "Pay.Invoice:POST", "Pay.InvoicePdf:GET", "Pay.InvoiceView:GET", "Pay.InvoiceDownload:POST", "Pay.InvoiceConfirm:POST", "Pay.InvoiceWrong:POST",
            // Public e-invoice lookup (operator 2026-12-02; reviewed: picture captcha used once, rate-limited, only an issued invoice
            // whose lookup code is unique; a wrong code and a wrong captcha get the same answer).
            "PayLookup.Index:GET", "PayLookup.Captcha:GET", "PayLookup.Download:POST",
            // Operator 2026-12-04: the PDF of the online viewer, reached only after the captcha by a random 48-hex key that lives 10 minutes.
            "PayLookup.ViewerPdfFile:GET", "PayLookup.Viewer:GET",
            // Product sale page (operator 2026-12-03; reviewed: opened only by the product's random 32-character token while it is on
            // sale, rate-limited, antiforgery on the buyer form; it makes one order per buyer and product within 30 minutes).
            "Sale.Index:GET", "Sale.Buy:POST", "Sale.QrPng:GET", "Sale.Image:GET", "Sale.Picture:GET",
            // Operator 2026-12-05: the public storefront (open only while switched on) and its pictures and QR; read only.
            "Storefront.Index:GET", "Storefront.Banner:GET", "Storefront.Logo:GET", "Storefront.QrPng:GET",
            // Public payment page of a payment collection (operator 2026-11-27; reviewed: read only, opened only by a random
            // 32-character token, rate-limited; shows the collection's orders and QR, nothing else of the company).
            "CollectionPay.Index:GET", "CollectionPay.Status:GET", "CollectionPay.Logo:GET",
            // SERVICE-PACKAGES phase 7 (operator 2026-12-03; reviewed: read only, same random token and rate limit as the payment pages;
            // the company's default template, sanitised HTML with every value encoded; nothing else of the company).
            "Pay.PaymentRequest:GET", "CollectionPay.PaymentRequest:GET",
            // Zalo Mini App JSON API (ZALO-MINI-APP, operator 2026-11-13; reviewed: no cookie, so no antiforgery; rate-limited;
            // CORS limited to the Mini App origins; the Zalo user and phone are read from Zalo with the client's tokens, never
            // taken from the body; QR one-time 5 min; password path shares the web login limiter; calls need a signed session).
            "ZaloMiniApp.Resume:POST", "ZaloMiniApp.Qr:POST", "ZaloMiniApp.Login:POST", "ZaloMiniApp.Select:POST", "ZaloMiniApp.Me:GET", "ZaloMiniApp.Logout:POST",
            // Company API (SERVICE-PACKAGES phase 6, operator 2026-12-03; reviewed: no cookie, so no antiforgery; every call needs an
            // X-Api-Key of a workspace whose plan has the API (SHA-256 hashed, revocable); rate-limited per key; scoped to that workspace).
            "ApiOrders.Create:POST", "ApiOrders.Get:GET", "ApiOrders.List:GET",
            // Same rules for payment collections and the read-only buyer list (operator 2026-12-03).
            "ApiCollections.Create:POST", "ApiCollections.Get:GET", "ApiCollections.List:GET", "ApiContacts.List:GET",
            // Public API reference "Tài liệu API" (operator 2026-12-03; reviewed: static text, no data, no form).
            "ApiDocs.Index:GET" }, anonymous);
        // Everything else falls under the authenticated fallback policy.
        Assert.NotNull(f.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<AuthorizationOptions>>().Value.FallbackPolicy);
    }

    [Fact]
    public void EveryAdminPostActionValidatesAntiforgery()
    {
        using var f = Admin();
        var posts = Inventory(f.Services).Where(e => e.Name.EndsWith(":POST")).ToList();
        Assert.NotEmpty(posts);
        Assert.All(posts, e => Assert.True(e.Antiforgery, $"{e.Name} lacks antiforgery validation"));
    }

    private sealed record EndpointInfo(string Name, bool Anonymous, bool Protected, bool Antiforgery);

    private static List<EndpointInfo> Inventory(IServiceProvider services) =>
        services.GetRequiredService<EndpointDataSource>().Endpoints
            .Select(e => (Endpoint: e, Action: e.Metadata.GetMetadata<ControllerActionDescriptor>()))
            .Where(x => x.Action is not null)
            .Select(x =>
            {
                var methods = x.Endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods;
                var verb = methods is { Count: > 0 } ? string.Join("|", methods) : "ANY";
                var name = $"{x.Action!.ControllerName}.{x.Action.ActionName}:{verb}";
                var anonymous = x.Endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null;
                var authorize = x.Endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Any();
                var antiforgery = x.Endpoint.Metadata.Any(m => m is ValidateAntiForgeryTokenAttribute or AutoValidateAntiforgeryTokenAttribute)
                    || x.Action.FilterDescriptors.Any(fd => fd.Filter is ValidateAntiForgeryTokenAttribute or AutoValidateAntiforgeryTokenAttribute);
                return new EndpointInfo(name, anonymous, authorize, antiforgery);
            })
            .DistinctBy(e => e.Name)
            .ToList();

    private sealed class EmptyStore : ICustomerStore
    {
        public Task<CustomerUser?> FindUser(string username) => Task.FromResult<CustomerUser?>(null);
        public Task<CustomerUser?> FindUser(Guid id) => Task.FromResult<CustomerUser?>(null);
        public Task<IReadOnlyList<CustomerMembership>> Memberships(Guid userId) => Task.FromResult<IReadOnlyList<CustomerMembership>>([]);
        public Task<bool> ChangePassword(Guid id, string oldHash, string newHash) => Task.FromResult(false);
        public Task TouchLogin(Guid id) => Task.CompletedTask;
    }
}
