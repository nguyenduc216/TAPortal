using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using QRCoder;
using TACustomerPortal.Web.Services;
using TAPortal.Integrations.Notifications;
using TAPortal.Shared;

namespace TACustomerPortal.Web.Controllers;

/// <summary>
/// A product's public sale page (/sp/{token}, operator 2026-12-03): the product (name, price, description, picture) and the
/// buyer form; "Tiến hành mua hàng" makes the order and its payment QR, sends the QR to the buyer's Zalo and opens the order's
/// payment page. Only the random token opens it, and only while the product is on sale.
/// </summary>
[AllowAnonymous, Route("sp/{token}"), PaymentsDataUnavailable]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class SaleController(IProductStore products, ProductSales sales, IOrderPageStore pages, ISignupStore signups, IStorefrontStore stores) : Controller
{
    /// <summary>
    /// z: a step-2 link of the Zalo OA (operator 2026-12-03) carries the verified phone; the seller's own customer with that phone
    /// fills the form. Only that verified link shows a customer's details, never a phone typed on the page.
    /// </summary>
    [HttpGet(""), EnableRateLimiting("pay")]
    public async Task<IActionResult> Index(string token, string? z)
    {
        if (await products.SaleProductAsync(token) is not { } sale) return NotFound();
        var input = new SaleInput { IssueInvoice = true };
        string? existing = null;
        if (await pages.InvitePhoneAsync(z) is string phone)
        {
            input.Phone = phone;
            if (await sales.KnownBuyerAsync(sale.CustomerId, phone) is { } known)
                (input.Name, input.TaxCode, input.Address, input.Email) =
                    (TAPortal.Integrations.Tingee.OrderInvoiceRules.IsPlaceholder(known.Name) ? null : known.Name, known.TaxCode, known.Address, known.Email);
            if (SellsPackage(sale)) existing = await signups.OwnerUsernameByPhoneAsync(phone);
        }
        // Operator 2026-12-03: the sign-in name follows the company name, the phone only without one; the page suggests it as
        // the name or phone is typed (customer.js), and Buy applies the same default when it is left empty.
        ViewData["OaLink"] = await OaLinkAsync();
        await ExtrasAsync(sale);
        return View(new SalePageVm(token, sale, input, null, null, input.Phone is not null ? z : null, input.Phone is not null, SellsPackage(sale), existing));
    }

    [HttpPost(""), EnableRateLimiting("lookup")]
    public async Task<IActionResult> Buy(string token, SaleInput input, string? z)
    {
        if (await products.SaleProductAsync(token) is not { } sale) return NotFound();
        // Operator 2026-12-05: a "Liên hệ báo giá" product (price 0) is not ordered here; its page shows the seller's contact.
        if (sale.Product.IsQuote) return Redirect(Url.Action(nameof(Index), new { token }) ?? "/");
        var invited = await pages.InvitePhoneAsync(z);
        if (invited is not null) input.Phone = invited;
        // Operator 2026-12-03: a package product asks for the sign-in name of the account made after payment, unless the
        // verified phone already owns an account (the package goes there).
        var existing = SellsPackage(sale) && invited is not null ? await signups.OwnerUsernameByPhoneAsync(invited) : null;
        string? username = null;
        if (SellsPackage(sale) && existing is null)
        {
            username = string.IsNullOrWhiteSpace(input.Username) ? DefaultUsername(input) : input.Username.Trim().ToLowerInvariant();
            input.Username = username;
            string? error = username is null ? "Nhập tên đăng nhập." : !UsernameRules.IsValid(username) ? UsernameRules.Error
                : await signups.UsernameTakenAsync(username) ? "Tên đăng nhập này đã có người dùng. Vui lòng chọn tên khác." : null;
            if (error is not null)
            {
                Response.StatusCode = StatusCodes.Status400BadRequest;
                await ExtrasAsync(sale);
                return View("Index", new SalePageVm(token, sale, input, null, new Dictionary<string, string> { [nameof(SaleInput.Username)] = error }, invited is null ? null : z, invited is not null, true, null));
            }
        }
        var result = await sales.BuyAsync(sale, input, HttpContext.RequestAborted);
        if (result.PayToken is string pay)
        {
            if (username is not null && result.OrderId is Guid orderId) await products.SaveSaleUsernameAsync(orderId, username);
            // Operator 2026-12-03: the buyer stays here; a popup says the order is made and sends them back to the Zalo OA,
            // where the QR (and later the invoice and the sign-in details) arrive. Only when Zalo got nothing, the payment page.
            TempData["SaleOrderNo"] = result.OrderNo;
            // Operator 2026-12-03: the buyer is told when the package goes to an account that already exists.
            if (SellsPackage(sale))
            {
                var tax = TaxCodeRules.Normalize(input.TaxCode);
                if (tax is not null && await signups.TaxCodeHasAccountAsync(tax))
                    TempData["SaleAccount"] = "Mã số thuế này đã có tài khoản Hóa đơn tự động: sau khi thanh toán, gói được cộng vào tài khoản đó.";
                else if (tax is null && existing is not null)
                    TempData["SaleAccount"] = $"Số điện thoại này đã có tài khoản {existing}: sau khi thanh toán, gói được cộng vào tài khoản này.";
            }
            TempData["SaleZalo"] = result.ZaloSent;
            if (!result.ZaloSent) TempData["SalePay"] = Url.Action("Index", "Pay", new { token = pay });
            return Redirect(Url.Action(nameof(Index), new { token, z = invited is null ? null : z }) ?? "/");
        }
        Response.StatusCode = StatusCodes.Status400BadRequest;
        await ExtrasAsync(sale);
        return View("Index", new SalePageVm(token, sale, input, result.Error, result.FieldErrors, invited is null ? null : z, invited is not null, SellsPackage(sale), existing));
    }

    /// <summary>
    /// Operator 2026-12-05: the product's extra pictures (the slide with the main one) and, when the product is listed on the
    /// company's open storefront, the way back to it.
    /// </summary>
    private async Task ExtrasAsync(SaleProduct sale)
    {
        try
        {
            ViewData["Pictures"] = await products.PicturesAsync(sale.CustomerId, sale.Product.Id);
            if (sale.Product.ShowInStore) ViewData["StoreSlug"] = await stores.OpenSlugAsync(sale.CustomerId);
            if (sale.Product.IsQuote) ViewData["Contact"] = await stores.ContactAsync(sale.CustomerId);
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { }   // the page still sells without them
    }

    /// <summary>The QR of this sale page (seller's "Tải ảnh QR"); always the public address so it works on any printout.</summary>
    /// <summary>T.A's Zalo OA (the system OA) for "Quay lại Zalo OA"; null when not set.</summary>
    private async Task<string?> OaLinkAsync()
    {
        if (HttpContext.RequestServices.GetService<NotificationSettings>() is not { } settings) return null;
        try { return await settings.SystemOaIdAsync(HttpContext.RequestAborted) is string id ? ZaloOaController.OaLink(id) : null; }
        catch (Exception ex) when (ex is not OperationCanceledException) { return null; }
    }

    private static bool SellsPackage(SaleProduct sale) => sale.Product.ServicePackageId is not null;

    private static string? DefaultUsername(SaleInput input) =>
        UsernameRules.FromCompany(TAPortal.Integrations.Tingee.OrderInvoiceRules.IsPlaceholder(input.Name) ? null : input.Name) is { Length: > 0 } fromName ? fromName : ProductSales.Phone(input.Phone) is string phone ? UsernameRules.FromPhone(phone) : null;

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

    [HttpGet("image/{pictureId:guid}"), EnableRateLimiting("pay")]
    public async Task<IActionResult> Picture(string token, Guid pictureId)
    {
        if (await products.SaleProductAsync(token) is not { } sale) return NotFound();
        return await products.PictureAsync(sale.CustomerId, sale.Product.Id, pictureId) is { } image ? PayController.LogoFile(this, image) : NotFound();
    }

    [HttpGet("image"), EnableRateLimiting("pay")]
    public async Task<IActionResult> Image(string token)
    {
        if (await products.SaleProductAsync(token) is not { } sale) return NotFound();
        return await products.ImageAsync(sale.CustomerId, sale.Product.Id) is { } image ? PayController.LogoFile(this, image) : NotFound();
    }
}

/// <summary>SellsPackage: the product sells a Hóa đơn tự động package (set in T.A Portal); ExistingUsername: the verified phone's account.</summary>
public sealed record SalePageVm(string Token, SaleProduct Sale, SaleInput Input, string? Error, IReadOnlyDictionary<string, string>? FieldErrors, string? Invite = null,
    bool PhoneVerified = false, bool SellsPackage = false, string? ExistingUsername = null)
{
    public string? FieldError(string name) => FieldErrors is not null && FieldErrors.TryGetValue(name, out var e) ? e : null;
}
