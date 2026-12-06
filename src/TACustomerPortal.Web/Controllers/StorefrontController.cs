using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using QRCoder;
using TACustomerPortal.Web.Services;
using TAPortal.Integrations.Branding;
using TAPortal.Integrations.Notifications;

namespace TACustomerPortal.Web.Controllers;

/// <summary>
/// A company's public storefront (/gian-hang/{slug}, operator 2026-12-05): banner, logo, name, hotline and the other public
/// details, then the products ticked "Hiện trên gian hàng" with picture, name, price and promotion, searchable by name; each
/// opens the product's sale page. Only while the storefront is on and the company active.
/// </summary>
[AllowAnonymous, Route("gian-hang/{slug}"), PaymentsDataUnavailable]
public sealed class StorefrontController(IStorefrontStore stores, ILogoStore logos) : Controller
{
    [HttpGet(""), EnableRateLimiting("pay")]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    /// z (operator 2026-12-05): the Zalo OA's step-2 link carries the phone verified there; while it is valid each product link
    /// passes it on, so the sale page fills that phone in as it does for the OA's own product links.
    public async Task<IActionResult> Index(string slug, string? z)
    {
        if (await stores.PublicAsync(slug) is not { } store) return NotFound();
        var logo = await logos.LogoVersionAsync(store.Store.CustomerId, null) is DateTime at ? LogoImage.Version(at) : null;
        ViewData["Self"] = PublicPayLinks.Url(HttpContext.RequestServices.GetService<IConfiguration>(), Url.Action(nameof(Index), new { slug }));
        var invite = z is { Length: > 0 } && HttpContext.RequestServices.GetService<IOrderPageStore>() is { } pages && await pages.InvitePhoneAsync(z) is not null ? z : null;
        return View(new StorefrontPageVm(slug, store, logo, invite));
    }

    [HttpGet("banner"), EnableRateLimiting("pay")]
    public async Task<IActionResult> Banner(string slug)
    {
        if (await stores.PublicAsync(slug) is not { } store) return NotFound();
        return await stores.BannerAsync(store.Store.CustomerId) is { } image ? PayController.LogoFile(this, image) : NotFound();
    }

    [HttpGet("logo"), EnableRateLimiting("pay")]
    public async Task<IActionResult> Logo(string slug)
    {
        if (await stores.PublicAsync(slug) is not { } store) return NotFound();
        return await logos.LogoAsync(store.Store.CustomerId, null) is { } logo ? PayController.LogoFile(this, logo) : NotFound();
    }

    /// <summary>The storefront's QR (seller's "Tải ảnh QR"): always the public address so it works on any printout.</summary>
    [HttpGet("qr.png"), EnableRateLimiting("pay")]
    public async Task<IActionResult> QrPng(string slug, bool download = false)
    {
        if (await stores.PublicAsync(slug) is null) return NotFound();
        var url = PublicPayLinks.Url(HttpContext.RequestServices.GetService<IConfiguration>(), Url.Action(nameof(Index), new { slug }))!;
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(url, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data).GetGraphic(16, [17, 24, 39], [255, 255, 255], drawQuietZones: true);
        return download ? File(png, "image/png", $"QR-gian-hang-{slug}.png") : File(png, "image/png");
    }
}

public sealed record StorefrontPageVm(string Slug, PublicStore Store, string? LogoVersion, string? Invite = null);
