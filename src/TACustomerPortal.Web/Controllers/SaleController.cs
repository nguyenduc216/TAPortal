using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using QRCoder;
using TACustomerPortal.Web.Services;
using TAPortal.Integrations.Notifications;

namespace TACustomerPortal.Web.Controllers;

/// <summary>
/// A product's public sale page (/sp/{token}, operator 2026-12-03): the product (name, price, description, picture) and the
/// buyer form; "Tiến hành mua hàng" makes the order and its payment QR, sends the QR to the buyer's Zalo and opens the order's
/// payment page. Only the random token opens it, and only while the product is on sale.
/// </summary>
[AllowAnonymous, Route("sp/{token}"), PaymentsDataUnavailable]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class SaleController(IProductStore products, ProductSales sales, IOrderPageStore pages) : Controller
{
    /// <summary>
    /// z: a step-2 link of the Zalo OA (operator 2026-12-03) carries the verified phone; the seller's own customer with that phone
    /// fills the form. Only that verified link shows a customer's details, never a phone typed on the page.
    /// </summary>
    [HttpGet(""), EnableRateLimiting("pay")]
    public async Task<IActionResult> Index(string token, string? z)
    {
        if (await products.SaleProductAsync(token) is not { } sale) return NotFound();
        var input = new SaleInput();
        if (await pages.InvitePhoneAsync(z) is string phone)
        {
            input.Phone = phone;
            if (await sales.KnownBuyerAsync(sale.CustomerId, phone) is { } known)
                (input.Name, input.TaxCode, input.Address, input.Email) = (known.Name, known.TaxCode, known.Address, known.Email);
        }
        return View(new SalePageVm(token, sale, input, null, null, input.Phone is not null ? z : null, input.Phone is not null));
    }

    [HttpPost(""), EnableRateLimiting("lookup")]
    public async Task<IActionResult> Buy(string token, SaleInput input, string? z)
    {
        if (await products.SaleProductAsync(token) is not { } sale) return NotFound();
        var invited = await pages.InvitePhoneAsync(z);
        if (invited is not null) input.Phone = invited;
        var result = await sales.BuyAsync(sale, input, HttpContext.RequestAborted);
        if (result.PayToken is string pay)
        {
            TempData["Success"] = result.ZaloSent
                ? $"Đã tạo đơn {result.OrderNo}. Mã QR thanh toán đã được gửi vào Zalo của bạn; bạn cũng có thể quét mã ngay bên dưới."
                : $"Đã tạo đơn {result.OrderNo}. Quét mã QR bên dưới bằng ứng dụng ngân hàng để thanh toán.";
            return Redirect(Url.Action("Index", "Pay", new { token = pay }) ?? "/");
        }
        Response.StatusCode = StatusCodes.Status400BadRequest;
        return View("Index", new SalePageVm(token, sale, input, result.Error, result.FieldErrors, invited is null ? null : z, invited is not null));
    }

    /// <summary>The QR of this sale page (seller's "Tải ảnh QR"); always the public address so it works on any printout.</summary>
    [HttpGet("qr.png"), EnableRateLimiting("pay")]
    public async Task<IActionResult> QrPng(string token, bool download = false)
    {
        if (await products.SaleProductAsync(token) is not { } sale) return NotFound();
        var url = PublicPayLinks.Url(HttpContext.RequestServices.GetService<IConfiguration>(), Url.Action(nameof(Index), new { token }))!;
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(url, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data).GetGraphic(16, [17, 24, 39], [255, 255, 255], drawQuietZones: true);
        return download ? File(png, "image/png", $"QR-{sale.Product.Name}.png") : File(png, "image/png");
    }

    [HttpGet("image"), EnableRateLimiting("pay")]
    public async Task<IActionResult> Image(string token)
    {
        if (await products.SaleProductAsync(token) is not { } sale) return NotFound();
        return await products.ImageAsync(sale.CustomerId, sale.Product.Id) is { } image ? PayController.LogoFile(this, image) : NotFound();
    }
}

public sealed record SalePageVm(string Token, SaleProduct Sale, SaleInput Input, string? Error, IReadOnlyDictionary<string, string>? FieldErrors, string? Invite = null,
    bool PhoneVerified = false)
{
    public string? FieldError(string name) => FieldErrors is not null && FieldErrors.TryGetValue(name, out var e) ? e : null;
}
