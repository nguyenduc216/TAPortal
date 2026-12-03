using Microsoft.Extensions.Options;
using TAPortal.Shared;
using TAPortal.Integrations;
using TAPortal.Integrations.Tingee;
using TAPortal.Integrations.Notifications;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = TingeeWebhookEndpoints.MaxBodyBytes);
builder.Services.Configure<IISServerOptions>(options => options.MaxRequestBodySize = TingeeWebhookEndpoints.MaxBodyBytes);
// Durable inbox when a connection string is configured; otherwise AddTingee keeps the "unavailable" inbox (503 + retry).
if (!string.IsNullOrWhiteSpace(builder.Configuration["Database:ConnectionString"]))
{
    builder.Services.AddSingleton<ITingeeWebhookInbox, SqlTingeeWebhookInbox>();
    // Stored payment webhooks are applied to customer orders in the background (TingeePaymentProcessor).
    builder.Services.AddSingleton<ITingeePaymentLedger, SqlTingeePaymentLedger>();
    builder.Services.AddScoped<TingeePaymentProcessor>();
    builder.Services.AddHostedService<TingeePaymentWorker>();
    // Paid QR orders get their e-invoice (MISA meInvoice or Viettel SInvoice) here when the company turned automatic invoices on (OrderInvoicer).
    builder.Services.AddScoped<IOrderInvoiceStore, SqlOrderInvoiceStore>();
    builder.Services.AddScoped<OrderInvoicer>();
    builder.Services.AddHostedService<OrderInvoiceWorker>();
    // Payment notifications (Zalo OA / Telegram / SMTP) are planned and sent from here (NotificationDispatcher).
    TAPortal.Integrations.Notifications.NotificationServiceCollectionExtensions.AddNotifications(builder.Services, worker: true);
    // Zalo OA chat with the buyers (operator 2026-12-01): webhook /zalo/oa, QR picture answers (ZaloOaChat).
    TAPortal.Integrations.Notifications.ZaloOaChatEndpoints.AddZaloOaChat(builder.Services);
    // SERVICE-PACKAGES phase 2: every incoming transaction is counted against the company's package (ServiceUsageMeter).
    builder.Services.AddScoped<IServiceUsageStore, SqlServiceUsageStore>();
    builder.Services.AddScoped<TAPortal.Webhooks.ServiceUsageMeter>();
    // SERVICE-PACKAGES phase 4: monthly overage bills (ServiceBillingRunner, hourly in the same worker).
    builder.Services.AddScoped<IServiceBillingStore, SqlServiceBillingStore>();
    builder.Services.AddScoped<TAPortal.Webhooks.ServiceBillingRunner>();
    // SERVICE-PACKAGES phase 6: the companies' own webhooks (signed JSON per payment applied to an order).
    builder.Services.AddScoped<TAPortal.Integrations.Billing.ICustomerWebhookStore, TAPortal.Integrations.Billing.SqlCustomerWebhookStore>();
    builder.Services.AddScoped<TAPortal.Integrations.Billing.CustomerWebhookDispatcher>();
    builder.Services.AddHostedService<TAPortal.Webhooks.CustomerWebhookWorker>();
    builder.Services.AddHostedService<TAPortal.Webhooks.ServiceUsageWorker>();
    // Operator 2026-12-03: T.A's package products paid through the Zalo OA sale pages activate the package on the buyer's
    // account (found or created) and send the sign-in details and the invoice link on Zalo (PackageSaleActivator).
    Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddScoped<IServicePackageStore, SqlServicePackageStore>(builder.Services);
    builder.Services.AddScoped<TAPortal.Webhooks.IPackageSaleStore, TAPortal.Webhooks.SqlPackageSaleStore>();
    builder.Services.AddScoped<TAPortal.Webhooks.IPackageSaleMessenger, TAPortal.Webhooks.ZaloPackageSaleMessenger>();
    builder.Services.AddScoped<TAPortal.Webhooks.PackageSaleActivator>();
    builder.Services.AddHostedService<TAPortal.Webhooks.PackageSaleWorker>();
    // Operator 2026-12-03: T.A Portal's customers and the buyers of T.A's account on Hóa đơn tự động, linked both ways.
    builder.Services.AddHostedService<TAPortal.Webhooks.TaCustomerSyncWorker>();
}
builder.Services.AddTingee(builder.Configuration);

var app = builder.Build();
app.UseTaSecurityHeaders();

var tingee = app.Services.GetRequiredService<IOptions<TingeeOptions>>().Value;
if (!tingee.IsConfigured)
    app.Logger.LogCritical("WEBHOOKS_TINGEE_NOT_CONFIGURED: Tingee__ClientId/Tingee__SecretKey missing; Tingee webhooks will be refused with 503.");
if (!app.Services.GetRequiredService<ITingeeWebhookInbox>().IsAvailable)
    app.Logger.LogCritical("WEBHOOKS_INBOX_UNAVAILABLE: webhook inbox not configured; Tingee webhooks will be refused with 503 so Tingee retries.");

// /health: JSON state for the deploy health check and monitoring (503 when keys or the inbox database are missing);
// /: the same state as a page. Neither shows secrets.
app.MapGet("/health", async (HttpContext http) =>
{
    var report = await WebhookHealth.CheckAsync(http.RequestServices, http.RequestAborted);
    http.Response.Headers.CacheControl = "no-store";
    return Results.Json(report, statusCode: report.Healthy ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable);
});
app.MapGet("/", async (HttpContext http) =>
{
    var report = await WebhookHealth.CheckAsync(http.RequestServices, http.RequestAborted);
    http.Response.Headers.CacheControl = "no-store";
    var page = WebhookHealth.Page(report);
    // Zalo domain verification by meta tag (the code set in Admin → Zalo OA hệ thống); the file method is /zalo_verifier<code>.html.
    if (http.RequestServices.GetService<TAPortal.Integrations.Notifications.ZaloOaChat>() is { } chat && await chat.SettingsAsync(http.RequestAborted) is { Verifier: string code })
        page = page.Replace("<head>", $"<head><meta name=\"zalo-platform-site-verification\" content=\"{code}\" />", StringComparison.OrdinalIgnoreCase);
    return Results.Content(page, "text/html; charset=utf-8", statusCode: report.Healthy ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable);
});
app.MapTingeeWebhooks();
app.MapZaloOaChat();

app.Run();

public partial class Program
{
}
