using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Memory;
using TACustomerPortal.Web.Services;
using TAPortal.Integrations.Notifications;
using Xunit;

namespace TACustomerPortal.Tests;

// Operator 2026-12-02: buyer links use app.hoadontudong.vn; /pay alone is the invoice lookup behind a picture captcha.
public sealed class SafePayLookupTests
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public void BuyerLinksUseTheAppAddress()
    {
        Assert.Equal("https://app.hoadontudong.vn", PublicPayLinks.Base(null));
        Assert.Equal("https://app.hoadontudong.vn/pay/abc", PublicPayLinks.Url(null, "/pay/abc"));
        Assert.Equal(PublicPayLinks.DefaultBase, ZaloOaChat.DefaultPayBaseUrl);
    }

    [Fact]
    public void ACaptchaIsAPictureAcceptedOnceAndNeverWithAWrongOrForgedAnswer()
    {
        var clock = new Clock(new DateTimeOffset(2026, 12, 2, 8, 0, 0, TimeSpan.Zero));
        var captcha = new PayCaptcha(new EphemeralDataProtectionProvider(), new MemoryCache(new MemoryCacheOptions()), clock);
        var (png, cookie) = captcha.Create();
        Assert.True(png.Length > 500);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, png[..4]);
        Assert.DoesNotContain("|", cookie);                                   // the answer is not readable from the cookie

        Assert.False(captcha.Check(cookie, "AAAAA"));                         // wrong (alphabet has no lookalike pairs; 1 in 28 million)
        Assert.False(captcha.Check(cookie, "AAAAA"));                         // and the challenge is now used up
        Assert.False(captcha.Check(null, "AAAAA"));
        Assert.False(captcha.Check("forged", "AAAAA"));
        var (_, other) = captcha.Create();
        clock.Now = clock.Now.Add(PayCaptcha.Lifetime).AddSeconds(1);
        Assert.False(captcha.Check(other, "AAAAA"));                          // expired
    }

    [Fact]
    public void ThePublicLookupPageAsksForTheCodeAndTheCaptcha()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "TAPortal.sln"))) dir = dir.Parent;
        var web = Path.Combine(dir!.FullName, "src", "TACustomerPortal.Web");
        var view = File.ReadAllText(Path.Combine(web, "Views", "PayLookup", "Index.cshtml"));
        Assert.Contains("name=\"lookupCode\"", view);
        Assert.Contains("name=\"captchaAnswer\"", view);
        Assert.Contains("src=\"/pay/captcha.png", view);
        Assert.Contains("@Html.AntiForgeryToken()", view);
        var controller = File.ReadAllText(Path.Combine(web, "Controllers", "PayLookupController.cs"));
        Assert.Contains("EnableRateLimiting(\"lookup\")", controller);
        Assert.Contains("captcha.Check(", controller);
        // Operator 2026-12-04: view online and download, both behind the same form (code + captcha).
        Assert.Contains("name=\"mode\" value=\"view\"", view);
        Assert.Contains("name=\"mode\" value=\"download\"", view);
        var check = controller.IndexOf("captcha.Check(", StringComparison.Ordinal);
        Assert.True(check > 0 && check < controller.IndexOf("InvoicePdfs.FetchAsync", StringComparison.Ordinal));
        // Operator 2026-12-04: "Xem" opens a viewer drawn with pdf.js (browsers download PDFs), fed by a key made after the captcha.
        Assert.True(controller.IndexOf("cache.Set(ViewerCacheKey(key)", StringComparison.Ordinal) > check);
        Assert.Contains("return Redirect($\"/pay/xem/{key}\")", controller);
        Assert.Contains("RandomNumberGenerator.GetBytes(24)", controller);
        var viewer = File.ReadAllText(Path.Combine(web, "Views", "PayLookup", "Viewer.cshtml"));
        Assert.Contains("~/lib/pdfjs/pdf.min.js", viewer);
        Assert.Contains("data-cp-inv-pages", viewer);
        Assert.Contains("getDocument({ data })", viewer);     // no PDF request for a download manager to grab
        Assert.DoesNotContain("data-src=", viewer);
        Assert.Contains("?download=true", viewer);
    }
}
