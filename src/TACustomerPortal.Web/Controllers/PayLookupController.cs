using Microsoft.AspNetCore.Authorization;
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
public sealed class PayLookupController(IOrderPageStore pages, IPaymentStore store, PayCaptcha captcha) : Controller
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
    public async Task<IActionResult> Download(string? lookupCode, string? captchaAnswer)
    {
        var code = (lookupCode ?? "").Trim();
        var passed = captcha.Check(Request.Cookies[PayCaptcha.Cookie], captchaAnswer);
        Response.Cookies.Delete(PayCaptcha.Cookie, new CookieOptions { Path = "/pay" });
        if (!passed || code.Length is < 4 or > 60 || await pages.InvoiceByLookupAsync(code) is not { } hit)
            return View(nameof(Index), new PayLookupVm(code, WrongInput));
        var result = await InvoicePdfs.FetchAsync(HttpContext.RequestServices, store, hit.CustomerId, hit.InvoiceCode, HttpContext.RequestAborted);
        return result.Pdf is { } pdf
            ? File(pdf, "application/pdf", $"Hoa-don-{hit.OrderNo}.pdf")
            : View(nameof(Index), new PayLookupVm(code, NotReadable));
    }
}
