using System.Text.Encodings.Web;
using System.Text.Unicode;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.WebEncoders;
using TAWebsite.Core;
using TAWebsite.Core.Data;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
// Vietnamese text is written as-is (not as &#x...; entities): smaller pages, readable source.
builder.Services.Configure<WebEncoderOptions>(o => o.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All));
builder.Services.AddMemoryCache();
// Brotli/gzip for HTML, CSS, JS, SVG and JSON (3-4x smaller on mobile networks). Antiforgery tokens change on every response,
// so compressing pages that carry them over HTTPS does not leak them (BREACH).
builder.Services.AddResponseCompression(o =>
{
    o.EnableForHttps = true;
    o.Providers.Add<BrotliCompressionProvider>();
    o.Providers.Add<GzipCompressionProvider>();
    o.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(["image/svg+xml"]);
});
builder.Services.Configure<BrotliCompressionProviderOptions>(o => o.Level = System.IO.Compression.CompressionLevel.Fastest);
builder.Services.Configure<GzipCompressionProviderOptions>(o => o.Level = System.IO.Compression.CompressionLevel.Fastest);
builder.Services.AddSingleton<IWebsiteReader, SqlWebsiteReader>();
// Trợ lý AI of the tax comparison tool: settings, limits and usage in dbo.WebsiteToolSettings / dbo.WebsiteToolAiUsage.
builder.Services.AddSingleton<TAWebsite.Core.Tools.ITaxAssistantStore, TAWebsite.Core.Tools.SqlTaxAssistantStore>();
builder.Services.AddSingleton<TAWebsite.Web.Services.ITaxAssistantModel, TAWebsite.Web.Services.ClaudeTaxAssistantModel>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddAntiforgery(o => { o.Cookie.Name = "ta-web-af"; o.HeaderName = "X-CSRF-TOKEN"; });
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    // IIS (ANCM in-process) already provides the client address; behind a reverse proxy the operator sets KnownProxies.
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
});

var app = builder.Build();

if (string.IsNullOrWhiteSpace(app.Configuration["Database:ConnectionString"]))
    app.Logger.LogWarning("WEBSITE_DB_NOT_CONFIGURED: Database:ConnectionString is empty; the site shows its default content and cannot save contact requests");

app.UseForwardedHeaders();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/loi");
    app.UseHsts();
    // http://tuvangiaiphapta.vn/... -> https:// (301). Local addresses (health checks on the server) stay on http.
    app.Use((context, next) =>
    {
        var host = context.Request.Host.Host;
        if (context.Request.IsHttps || host is "localhost" or "127.0.0.1" or "::1" || !context.Request.Host.HasValue) return next(context);
        context.Response.StatusCode = StatusCodes.Status301MovedPermanently;
        context.Response.Headers.Location = "https://" + host + context.Request.PathBase + context.Request.Path + context.Request.QueryString;
        return Task.CompletedTask;
    });
}
// HEAD (link checkers, some crawlers) is answered like GET without a body instead of 405.
app.Use((context, next) =>
{
    if (!HttpMethods.IsHead(context.Request.Method)) return next(context);
    context.Request.Method = HttpMethods.Get;
    context.Response.Body = Stream.Null;
    return next(context);
});
app.UseResponseCompression();
app.Use((context, next) =>
{
    context.Response.OnStarting(() =>
    {
        var h = context.Response.Headers;
        h.XContentTypeOptions = "nosniff";
        h["Referrer-Policy"] = "strict-origin-when-cross-origin";
        // Microphone: the tax tool's assistant can take a spoken description (browser speech recognition, same origin only).
        h["Permissions-Policy"] = "camera=(), microphone=(self), geolocation=()";
        h.XFrameOptions = "SAMEORIGIN";
        // Pages always revalidate, so an edit saved in TA Portal shows on the next load (images and CSS keep their own cache).
        if (context.Response.ContentType?.StartsWith("text/html", StringComparison.OrdinalIgnoreCase) == true)
            h.CacheControl = "no-cache, max-age=0";
        return Task.CompletedTask;
    });
    return next(context);
});
app.UseStatusCodePagesWithReExecute("/khong-tim-thay");
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "public, max-age=86400"
});
app.UseRouting();
app.MapSiteAssets();
app.MapGet("/health", () => Results.Text("OK"));
app.MapGet("/favicon.ico", () => Results.Redirect("/ta-logo.png", permanent: true));
app.MapControllers();

app.Run();

public partial class Program;
