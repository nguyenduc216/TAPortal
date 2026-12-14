using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.HttpOverrides;
using System.Net;
using System.Threading.RateLimiting;
using TACustomerPortal.Web.Services;
using TACustomerPortal.Web.Security;
using TAPortal.Integrations;
using TAPortal.Shared;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllersWithViews(o => o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<PasswordService>();
builder.Services.AddSingleton<IPasswordSecurityStore, SqlPasswordSecurityStore>(); // weak password list, edited in the Admin portal (operator 2026-11-13)
builder.Services.AddSingleton<LoginAttemptLimiter>();
builder.Services.AddScoped<ICustomerStore, CustomerStore>();
builder.Services.AddScoped<ISignupStore, SqlSignupStore>();
builder.Services.AddSingleton<IPortalContentStore, SqlPortalContentStore>();
builder.Services.AddHttpClient(VietQrTaxCodeLookup.ClientName, c => { c.BaseAddress = new Uri("https://api.vietqr.io/"); c.Timeout = TimeSpan.FromSeconds(6); });
builder.Services.AddSingleton<ITaxCodeLookup, VietQrTaxCodeLookup>();
builder.Services.AddHttpClient(VietQrBankAppCatalog.ClientName, c => { c.BaseAddress = new Uri("https://api.vietqr.io/"); c.Timeout = TimeSpan.FromSeconds(10); });
builder.Services.AddSingleton<IBankAppCatalog>(sp => new VietQrBankAppCatalog(sp.GetRequiredService<IHttpClientFactory>(),
    sp.GetRequiredService<ILogger<VietQrBankAppCatalog>>(), TimeProvider.System));
builder.Services.AddScoped<ICurrentCustomerContext, CurrentCustomerContext>();
builder.Services.AddScoped<CustomerCookieEvents>();
builder.Services.AddScoped<IPaymentStore, SqlPaymentStore>();
builder.Services.AddScoped<IStandeeStore, SqlStandeeStore>(); // standee per receiving account (migration 077, operator 2026-11-30)
builder.Services.AddScoped<IProductStore, SqlProductStore>();
builder.Services.AddScoped<IStorefrontStore, SqlStorefrontStore>();   // product storefront (/gian-hang/{slug}, migration 103, operator 2026-12-05)
builder.Services.AddScoped<ISellerConsentStore, SqlSellerConsentStore>();   // confirmations by Zalo OTP (migration 112, operator 2026-12-14)
builder.Services.AddScoped<ISellerConsentNotice, ZnsSellerConsentNotice>();
builder.Services.AddScoped<SellerConsents>();
builder.Services.AddScoped<ITourReadStore, SqlTourReadStore>(); // page guides marked as read, per account (migration 085, operator 2026-12-01)
builder.Services.AddScoped<OrderPayments>();
builder.Services.AddScoped<IOrderPageStore, SqlOrderPageStore>();
builder.Services.AddMemoryCache();   // /pay invoice lookup: captcha answers used once
builder.Services.AddSingleton<PayCaptcha>();
builder.Services.AddSingleton<LoginCaptcha>(); // sign-in page captcha (operator 2026-12-07)
builder.Services.AddScoped<ProductSales>();   // product sale pages (/sp/{token}, operator 2026-12-03)
builder.Services.AddScoped<IPaymentCollectionStore, SqlPaymentCollectionStore>();
builder.Services.AddScoped<CollectionPayments>();
builder.Services.AddScoped<IRecurringStore, SqlRecurringStore>();
builder.Services.AddScoped<IDashboardStatsStore, SqlDashboardStatsStore>();
builder.Services.AddScoped<RecurringBilling>();
TAPortal.Integrations.Branding.LogoServiceCollectionExtensions.AddLogos(builder.Services);
builder.Services.AddScoped<TAPortal.Integrations.Tingee.IOrderInvoiceStore, TAPortal.Integrations.Tingee.SqlOrderInvoiceStore>();
builder.Services.AddScoped<TAPortal.Integrations.Tingee.OrderInvoicer>();
builder.Services.AddScoped<TAPortal.Integrations.Tingee.IPaymentTransactionStore, TAPortal.Integrations.Tingee.SqlPaymentTransactionStore>();
TAPortal.Integrations.Notifications.NotificationServiceCollectionExtensions.AddNotifications(builder.Services);
builder.Services.AddScoped<IServicePackageStore, SqlServicePackageStore>();
builder.Services.AddScoped<IServiceUsageStore, SqlServiceUsageStore>();
builder.Services.AddScoped<IServiceBillingStore, SqlServiceBillingStore>();
builder.Services.AddScoped<TACustomerPortal.Web.Services.ITeamStore, TACustomerPortal.Web.Services.SqlTeamStore>();
// SERVICE-PACKAGES phase 7: payment request templates; the analysis of uploaded forms calls the Claude API when a key is set.
builder.Services.AddScoped<TACustomerPortal.Web.Services.IPaymentRequestTemplateStore, TACustomerPortal.Web.Services.SqlPaymentRequestTemplateStore>();
builder.Services.AddScoped<TACustomerPortal.Web.Services.PaymentRequestPrinter>();
builder.Services.AddSingleton<TACustomerPortal.Web.Services.PaymentRequestAnalysisQuota>();
builder.Services.AddSingleton(sp => TACustomerPortal.Web.Services.PaymentRequestAiOptions.From(sp.GetRequiredService<IConfiguration>()));
builder.Services.AddSingleton<TACustomerPortal.Web.Services.IPaymentRequestAnalyzer, TACustomerPortal.Web.Services.AnthropicPaymentRequestAnalyzer>();
builder.Services.AddScoped<TACustomerPortal.Web.Services.IApiKeyStore, TACustomerPortal.Web.Services.SqlApiKeyStore>();
builder.Services.AddScoped<TAPortal.Integrations.Billing.ICustomerWebhookStore, TAPortal.Integrations.Billing.SqlCustomerWebhookStore>();
builder.Services.AddScoped<TAPortal.Integrations.Billing.IServiceSyncStore, TAPortal.Integrations.Billing.SqlServiceSyncStore>();
builder.Services.Configure<EmailOptions>(builder.Configuration.GetSection(EmailOptions.SectionName));
builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
builder.Services.AddScoped<IPasswordResetStore, SqlPasswordResetStore>();
builder.Services.AddTingee(builder.Configuration);
// Zalo Mini App sign-in API (/api/zalo-mini-app) and phone OTP (ZALO-MINI-APP, operator 2026-11-13).
TAPortal.Integrations.ZaloMiniApp.ZaloMiniAppServiceCollectionExtensions.AddZaloMiniApp(builder.Services, builder.Configuration);
builder.Services.AddScoped<TAPortal.Integrations.ZaloMiniApp.IMiniAppPasswordCheck, TACustomerPortal.Web.Controllers.MiniAppPasswordCheck>();
builder.Services.AddScoped<TAPortal.Integrations.ZaloMiniApp.MiniAppAuth>();
builder.Services.AddCors(o => o.AddPolicy(TACustomerPortal.Web.Controllers.MiniAppCors.Policy, p => p
    .WithOrigins(builder.Configuration.GetSection("ZaloMiniApp:AllowedOrigins").Get<string[]>() is { Length: > 0 } origins ? origins : new TAPortal.Integrations.ZaloMiniApp.ZaloMiniAppOptions().AllowedOrigins)
    .WithMethods("GET", "POST").WithHeaders("Content-Type", "Authorization")));
var protection = builder.Services.AddDataProtection().SetApplicationName("TA.CustomerPortal");
if (!string.IsNullOrWhiteSpace(builder.Configuration["DataProtection:KeyPath"]))
{
    protection.PersistKeysToFileSystem(new DirectoryInfo(builder.Configuration["DataProtection:KeyPath"]!));
    if (OperatingSystem.IsWindows())
        protection.ProtectKeysWithDpapi();
}

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
{
    o.Cookie.Name = "TA.Customer.Auth";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    o.LoginPath = "/account/login";
    o.AccessDeniedPath = "/account/access-denied";
    o.ExpireTimeSpan = TimeSpan.FromHours(2);
    o.SlidingExpiration = false;
    o.EventsType = typeof(CustomerCookieEvents);
});
builder.Services.AddAuthorization(o => o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.OnRejected = async (context, token) =>
    {
        context.HttpContext.Response.Headers.RetryAfter = "60";
        context.HttpContext.Response.ContentType = "text/plain; charset=utf-8";
        await context.HttpContext.Response.WriteAsync("Quá nhiều yêu cầu đăng nhập từ địa chỉ này. Vui lòng đợi 1 phút rồi thử lại.", token);
    };
    o.AddPolicy("lookup", context => RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    // Public order payment pages (/pay/{token}): page, logos and the status poll.
    o.AddPolicy("pay", context => RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    // Zalo Mini App API: sign-in steps and signed-in calls, per address.
    o.AddPolicy("miniapp", context => RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    // SERVICE-PACKAGES phase 6: the company API, per API key (else per address).
    o.AddPolicy("api", context => RateLimitPartition.GetFixedWindowLimiter(context.Request.Headers["X-Api-Key"].FirstOrDefault() is { Length: > 12 } k ? "k:" + k[..12] : context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    o.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
// Read configuration when options are resolved, including host-supplied configuration.
// No configured proxies means forwarded headers remain disabled.
builder.Services.AddOptions<ForwardedHeadersOptions>().Configure<IConfiguration>((options, configuration) =>
{
    var trustedProxies = configuration.GetSection("ReverseProxy:KnownProxies").Get<string[]>() ?? [];
    options.ForwardedHeaders = trustedProxies.Length == 0 ? ForwardedHeaders.None : ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 1;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
    foreach (var proxy in trustedProxies)
        options.KnownProxies.Add(IPAddress.Parse(proxy));
});
var app = builder.Build();
// Without a connection string every sign-in fails: make that visible at startup (no secret is logged).
if (string.IsNullOrWhiteSpace(app.Configuration["Database:ConnectionString"]))
    app.Logger.LogCritical("CUSTOMER_PORTAL_DB_NOT_CONFIGURED: set Database__ConnectionString for this site (TAPortalSys). Sign-in cannot work without it.");
app.UseForwardedHeaders();
app.UseTaSecurityHeaders();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/account/error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseMustChangePasswordGate();
// Operator 2026-11-13: once ZaloMiniApp:RequirePhoneVerification is on, an account must verify its phone (Zalo OTP) first.
TAPortal.Integrations.ZaloMiniApp.PhoneVerificationGate.UsePhoneVerificationGate(app, TACustomerPortal.Web.Controllers.ZaloController.Path,
    "/account/logout", "/account/error", "/account/access-denied", "/account/login", "/account/change-password", "/account/select-customer", "/api/zalo-mini-app", TAPortal.Shared.BuildInfo.Path);
app.MapControllerRoute("default", "{controller=Dashboard}/{action=Index}/{id?}");
app.MapBuildInfo();
app.Run();
public partial class Program
{
}
