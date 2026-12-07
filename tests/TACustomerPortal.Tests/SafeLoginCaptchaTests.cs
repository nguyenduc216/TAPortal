extern alias admin;

using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TACustomerPortal.Web.Services;
using TAPortal.Shared;
using AdminServices = admin::TAPortal.Web.Services;

namespace TACustomerPortal.Tests;

// LOGIN-CAPTCHA (operator 2026-12-07): both sign-in pages ask for the code in a picture. A missing, wrong, expired or reused
// answer is refused before any account lookup; the right answer goes on to the usual password check. No SQL.
public sealed class SafeLoginCaptchaTests
{
    private const string Password = "Memory-only!123";
    private const string Answer = "ABCDE";
    private const string CustomerPurpose = "TACustomerPortal.LoginCaptcha.v1";
    private const string AdminPurpose = "TAPortal.Web.LoginCaptcha.v1";

    // ---- Hóa đơn tự động (TACustomerPortal.Web) -----------------------------------------------------------------------
    [Fact]
    public async Task CustomerLoginPageShowsTheCaptcha()
    {
        using var f = CustomerFactory(new CustomerStore());
        var html = await Client(f, new CookieContainer()).GetStringAsync("/account/login");
        Assert.Contains("data-cp-login-captcha-img", html);
        Assert.Contains("name=\"captchaAnswer\"", html);
        Assert.Contains("/account/captcha.png", html);
    }

    [Fact]
    public async Task CustomerCaptchaIsAPngWithAProtectedCookieForTheSignInPathOnly()
    {
        using var f = CustomerFactory(new CustomerStore());
        var response = await Client(f, new CookieContainer()).GetAsync("/account/captcha.png");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }, (await response.Content.ReadAsByteArrayAsync())[..4]);
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith(LoginCaptchaRules.CookieName + "=", StringComparison.Ordinal));
        Assert.Contains("path=/account/login", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Answer, cookie);
    }

    [Theory]
    [InlineData("")]
    [InlineData("WRONG")]
    public async Task CustomerWrongOrMissingAnswerIsRefusedBeforeTheAccountLookup(string answer)
    {
        var store = new CustomerStore();
        using var f = CustomerFactory(store);
        var jar = new CookieContainer();
        var c = Client(f, jar);
        await c.GetAsync("/account/captcha.png");   // a real picture: its answer is unknown to the test
        var response = await PostCustomer(c, answer);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(LoginCaptchaRules.WrongAnswer, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
        Assert.Equal(0, store.Lookups);
    }

    [Fact]
    public async Task CustomerRightAnswerSignsInAndTheSamePictureNeverPassesTwice()
    {
        var store = new CustomerStore();
        using var f = CustomerFactory(store);
        var jar = new CookieContainer();
        var c = Client(f, jar);
        var cookie = Challenge(f.Services, CustomerPurpose, Answer, TimeSpan.FromMinutes(5));
        jar.Add(new Uri("https://localhost/account/login"), new Cookie(LoginCaptchaRules.CookieName, cookie, "/account/login"));
        var first = await PostCustomer(c, " abcde ");   // case and spaces do not matter
        Assert.Equal(HttpStatusCode.Redirect, first.StatusCode);
        Assert.Equal(1, store.Lookups);

        var again = Client(f, jar = new CookieContainer());
        jar.Add(new Uri("https://localhost/account/login"), new Cookie(LoginCaptchaRules.CookieName, cookie, "/account/login"));
        var second = await PostCustomer(again, Answer);
        Assert.Contains(LoginCaptchaRules.WrongAnswer, WebUtility.HtmlDecode(await second.Content.ReadAsStringAsync()));
        Assert.Equal(1, store.Lookups);
    }

    [Fact]
    public async Task CustomerExpiredPictureIsRefused()
    {
        var store = new CustomerStore();
        using var f = CustomerFactory(store);
        var jar = new CookieContainer();
        jar.Add(new Uri("https://localhost/account/login"), new Cookie(LoginCaptchaRules.CookieName, Challenge(f.Services, CustomerPurpose, Answer, TimeSpan.FromMinutes(-1)), "/account/login"));
        var response = await PostCustomer(Client(f, jar), Answer);
        Assert.Contains(LoginCaptchaRules.WrongAnswer, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
        Assert.Equal(0, store.Lookups);
    }

    [Fact]
    public async Task APictureOfTheAdminPortalOrOfPayNeverPassesTheCustomerSignIn()
    {
        var store = new CustomerStore();
        using var f = CustomerFactory(store);
        foreach (var purpose in new[] { AdminPurpose, "TACustomerPortal.PayCaptcha.v1" })
        {
            var jar = new CookieContainer();
            jar.Add(new Uri("https://localhost/account/login"), new Cookie(LoginCaptchaRules.CookieName, Challenge(f.Services, purpose, Answer, TimeSpan.FromMinutes(5)), "/account/login"));
            var response = await PostCustomer(Client(f, jar), Answer);
            Assert.Contains(LoginCaptchaRules.WrongAnswer, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
        }
        Assert.Equal(0, store.Lookups);
    }

    [Fact]
    public async Task CustomerCaptchaCanBeSwitchedOffByConfiguration()
    {
        using var f = CustomerFactory(new CustomerStore(), required: false);
        var c = Client(f, new CookieContainer());
        Assert.DoesNotContain("name=\"captchaAnswer\"", await c.GetStringAsync("/account/login"));
        Assert.Equal(HttpStatusCode.Redirect, (await PostCustomer(c, null)).StatusCode);
    }

    // ---- T.A Portal (TAPortal.Web) ------------------------------------------------------------------------------------
    [Fact]
    public async Task AdminLoginPageShowsTheCaptchaAndTheImageIsAPng()
    {
        using var f = AdminFactory(new AdminStore());
        var c = Client(f, new CookieContainer());
        var html = await c.GetStringAsync("/Account/Login");
        Assert.Contains("data-ta-login-captcha-img", html);
        Assert.Contains("name=\"captchaAnswer\"", html);
        var image = await c.GetAsync("/Account/Captcha");
        Assert.Equal("image/png", image.Content.Headers.ContentType!.MediaType);
        Assert.Equal(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }, (await image.Content.ReadAsByteArrayAsync())[..4]);
        var cookie = Assert.Single(image.Headers.GetValues("Set-Cookie"), v => v.StartsWith(LoginCaptchaRules.CookieName + "=", StringComparison.Ordinal));
        Assert.Contains("path=/Account/Login", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("")]
    [InlineData("WRONG")]
    public async Task AdminWrongOrMissingAnswerIsRefusedBeforeTheAccountLookup(string answer)
    {
        var store = new AdminStore();
        using var f = AdminFactory(store);
        var c = Client(f, new CookieContainer());
        await c.GetAsync("/Account/Captcha");
        var response = await PostAdmin(c, answer);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains(LoginCaptchaRules.WrongAnswer, html);
        Assert.DoesNotContain(Password, html);
        Assert.Equal(0, store.Lookups);
    }

    [Fact]
    public async Task AdminRightAnswerSignsInAndTheSamePictureNeverPassesTwice()
    {
        var store = new AdminStore();
        using var f = AdminFactory(store);
        var cookie = Challenge(f.Services, AdminPurpose, Answer, TimeSpan.FromMinutes(5));
        var jar = new CookieContainer();
        jar.Add(new Uri("https://localhost/Account/Login"), new Cookie(LoginCaptchaRules.CookieName, cookie, "/Account/Login"));
        var first = await PostAdmin(Client(f, jar), Answer);
        Assert.Equal(HttpStatusCode.Redirect, first.StatusCode);
        Assert.Equal(1, store.Lookups);

        jar = new CookieContainer();
        jar.Add(new Uri("https://localhost/Account/Login"), new Cookie(LoginCaptchaRules.CookieName, cookie, "/Account/Login"));
        var second = await PostAdmin(Client(f, jar), Answer);
        Assert.Contains(LoginCaptchaRules.WrongAnswer, WebUtility.HtmlDecode(await second.Content.ReadAsStringAsync()));
        Assert.Equal(1, store.Lookups);
    }

    // ---- helpers -------------------------------------------------------------------------------------------------------
    /// <summary>A challenge in the exact format <see cref="ImageCaptcha"/> issues, with an answer the test knows.</summary>
    private static string Challenge(IServiceProvider services, string purpose, string answer, TimeSpan lifetime)
    {
        var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
        var expires = DateTimeOffset.UtcNow.Add(lifetime).ToUnixTimeSeconds();
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id + ":" + answer)));
        return services.GetRequiredService<IDataProtectionProvider>().CreateProtector(purpose).Protect($"{id}|{expires}|{hash}");
    }

    private static async Task<string> Token(HttpClient c, string path) =>
        WebUtility.HtmlDecode(Regex.Match(await c.GetStringAsync(path), "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);

    private static async Task<HttpResponseMessage> PostCustomer(HttpClient c, string? answer)
    {
        var form = new Dictionary<string, string> { ["Username"] = "customer", ["Password"] = Password, ["__RequestVerificationToken"] = await Token(c, "/account/login") };
        if (answer is not null) form[LoginCaptchaRules.AnswerField] = answer;
        return await c.PostAsync("/account/login", new FormUrlEncodedContent(form));
    }

    private static async Task<HttpResponseMessage> PostAdmin(HttpClient c, string answer) =>
        await c.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Username"] = "staff", ["Password"] = Password, [LoginCaptchaRules.AnswerField] = answer, ["__RequestVerificationToken"] = await Token(c, "/Account/Login")
        }));

    // Cookies are kept in a jar the test can fill; redirects are not followed.
    private static HttpClient Client<T>(WebApplicationFactory<T> f, CookieContainer jar) where T : class =>
        f.CreateDefaultClient(new Uri("https://localhost"), new CookieContainerHandler(jar));

    private static Dictionary<string, string?> Config(bool required) => new()
    {
        ["Database:ConnectionString"] = "INVALID: tests must never use SQL", ["DataProtection:KeyPath"] = "", ["LoginCaptcha:Required"] = required ? "true" : "false"
    };

    private static WebApplicationFactory<Program> CustomerFactory(CustomerStore store, bool required = true) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.UseEnvironment("Development")
            .ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(Config(required)))
            .ConfigureTestServices(s =>
            {
                s.RemoveAll<ICustomerStore>();
                s.AddSingleton<ICustomerStore>(store);
                s.AddDataProtection().UseEphemeralDataProtectionProvider();
            }));

    private static WebApplicationFactory<admin::Program> AdminFactory(AdminStore store) =>
        new WebApplicationFactory<admin::Program>().WithWebHostBuilder(b => b.UseEnvironment("Development")
            .ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(Config(true)))
            .ConfigureTestServices(s =>
            {
                s.RemoveAll<AdminServices.IAdminAuthStore>();
                s.AddSingleton<AdminServices.IAdminAuthStore>(store);
                s.AddDataProtection().UseEphemeralDataProtectionProvider();
            }));

    private sealed class CustomerStore : ICustomerStore
    {
        private static readonly CustomerUser User = new(Guid.Parse("12345678-0000-0000-0000-000000000001"), "customer", "Customer Person", null, new PasswordService().Hash(Password));
        private static readonly CustomerMembership Company = new(Guid.Parse("12345678-0000-0000-0000-0000000000aa"), "A", "Company Alpha", null, null, null, null, "OWNER");
        private int lookups;
        public int Lookups => lookups;
        public Task<CustomerUser?> FindUser(string username) { Interlocked.Increment(ref lookups); return Task.FromResult<CustomerUser?>(User); }
        public Task<CustomerUser?> FindUser(Guid id) => Task.FromResult<CustomerUser?>(id == User.Id ? User : null);
        public Task<IReadOnlyList<CustomerMembership>> Memberships(Guid userId) => Task.FromResult<IReadOnlyList<CustomerMembership>>([Company]);
        public Task<bool> ChangePassword(Guid id, string oldHash, string newHash) => Task.FromResult(false);
        public Task TouchLogin(Guid id) => Task.CompletedTask;
    }

    private sealed class AdminStore : AdminServices.IAdminAuthStore
    {
        private static readonly AdminServices.LoginCandidate User = new(Guid.Parse("6f9619ff-8b86-d011-b42d-00cf4fc964ff"), "staff", "Staff Person", null, null, new PasswordService().Hash(Password));
        private int lookups;
        public int Lookups => lookups;
        public Task<AdminServices.LoginCandidate?> FindLoginCandidateAsync(string username) { Interlocked.Increment(ref lookups); return Task.FromResult<AdminServices.LoginCandidate?>(User); }
        public Task<AdminServices.AuthGrants> LoadGrantsAsync(Guid userId) => Task.FromResult(new AdminServices.AuthGrants(["SYS_ADMIN"], []));
        public Task TouchLoginAsync(Guid userId) => Task.CompletedTask;
    }
}
