using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TACustomerPortal.Web.Models;
using TACustomerPortal.Web.Services;

namespace TACustomerPortal.Web.Controllers;

/// <summary>
/// Public e-invoice lookup (/pay, operator 2026-12-02): a buyer without an account types the lookup code from the invoice
/// message, answers the picture captcha and downloads the PDF. Only an issued invoice whose lookup code is unique is
/// returned; a wrong code and a wrong captcha get the same answer, and every request is rate-limited per address.
/// </summary>
[AllowAnonymous, Route("pay"), EnableRateLimiting("lookup"), PaymentsDataUnavailable]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class PayLookupController(IOrderPageStore pages, IPaymentStore store, PayCaptcha captcha, IMemoryCache cache) : Controller
{
    public const string WrongInput = "Mã tra cứu hoặc mã xác nhận không đúng. Vui lòng kiểm tra lại mã tra cứu trên tin nhắn hóa đơn và nhập mã xác nhận mới.";
    public const string NotReadable = "Chưa tải được hóa đơn lúc này. Vui lòng thử lại sau ít phút, hoặc liên hệ người bán.";

    [HttpGet("")]
    public IActionResult Index() => View(new PayLookupVm(null, null));

    [HttpGet("captcha.png")]
    public IActionResult Captcha()
    {
        var (png, cookie) = captcha.Create();
        Response.Cookies.Append(PayCaptcha.Cookie, cookie, new CookieOptions
        {
            HttpOnly = true, Secure = Request.IsHttps, SameSite = SameSiteMode.Lax, Path = "/pay", MaxAge = PayCaptcha.Lifetime, IsEssential = true
        });
        return File(png, "image/png");
    }

    [HttpPost("")]
    public async Task<IActionResult> Download(string? lookupCode, string? captchaAnswer, string? mode)
    {
        // Operator 2026-12-04: "Xem hóa đơn" shows the PDF in the browser, "Tải hóa đơn" downloads it; both need the captcha.
        var view = string.Equals(mode, "view", StringComparison.Ordinal);
        var code = (lookupCode ?? "").Trim();
        var passed = captcha.Check(Request.Cookies[PayCaptcha.Cookie], captchaAnswer);
        Response.Cookies.Delete(PayCaptcha.Cookie, new CookieOptions { Path = "/pay" });
        if (!passed || code.Length is < 4 or > 60 || await pages.InvoiceByLookupAsync(code) is not { } hit)
            return View(nameof(Index), new PayLookupVm(code, WrongInput));
        var result = await InvoicePdfs.FetchAsync(HttpContext.RequestServices, store, hit.CustomerId, hit.InvoiceCode, HttpContext.RequestAborted);
        if (result.Pdf is not { } pdf) return View(nameof(Index), new PayLookupVm(code, NotReadable));
        var name = $"Hoa-don-{hit.OrderNo}.pdf";
        if (!view) return File(pdf, "application/pdf", name);
        // Operator 2026-12-04: browsers (and Zalo's) often download a PDF instead of showing it, so "Xem" opens a viewer page
        // that draws the pages with pdf.js. The PDF waits in memory under a random key for ViewerLifetime; the key is the proof
        // that the captcha was answered, and the viewer's "Tải" link reuses it.
        var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        cache.Set(ViewerCacheKey(key), new ViewerPdf(pdf, name, hit.OrderNo), ViewerLifetime);
        // Post/redirect/get: the viewer is a plain GET page (like the order page's invoice), reloadable for ViewerLifetime.
        return Redirect($"/pay/xem/{key}");
    }

    /// <summary>
    /// The online viewer. The PDF rides inside the page (base64) and pdf.js draws it: download managers (IDM, Chrome's
    /// "download PDFs") grab any PDF response, which left the viewer stuck (operator 2026-12-04: "vẫn lỗi").
    /// </summary>
    [HttpGet("xem/{key:regex(^[[0-9a-f]]{{48}}$)}")]
    public IActionResult Viewer(string key)
    {
        if (!cache.TryGetValue(ViewerCacheKey(key), out ViewerPdf? hit) || hit is null)
            return View(nameof(Index), new PayLookupVm(null, ViewerExpired));
        return View("Viewer", new PayLookupViewerVm(key, hit.OrderNo, Convert.ToBase64String(hit.Pdf)));
    }

    public const string ViewerExpired = "Trang xem hóa đơn đã hết hạn (10 phút). Vui lòng nhập lại mã tra cứu và mã xác nhận.";
    public static readonly TimeSpan ViewerLifetime = TimeSpan.FromMinutes(10);
    private sealed record ViewerPdf(byte[] Pdf, string Name, string OrderNo);
    private static string ViewerCacheKey(string key) => "pay-lookup-view:" + key;

    /// <summary>The PDF behind a viewer page: inline for pdf.js, or as a download (?download=1); gone after ViewerLifetime.</summary>
    [HttpGet("xem/{key:regex(^[[0-9a-f]]{{48}}$)}.pdf")]
    public IActionResult ViewerPdfFile(string key, bool download = false)
    {
        if (!cache.TryGetValue(ViewerCacheKey(key), out ViewerPdf? hit) || hit is null) return NotFound();
        if (download) return File(hit.Pdf, "application/pdf", hit.Name);
        Response.Headers.ContentDisposition = "inline";
        return File(hit.Pdf, "application/pdf");
    }
}
