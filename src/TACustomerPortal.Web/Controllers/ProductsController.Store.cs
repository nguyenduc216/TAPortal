using Microsoft.AspNetCore.Mvc;
using TACustomerPortal.Web.Models;
using TACustomerPortal.Web.Services;
using TAPortal.Integrations.Branding;

namespace TACustomerPortal.Web.Controllers;

// "Trang gian hàng" (operator 2026-12-05): the company's public storefront, set up from Sản phẩm: on/off, address, banner,
// name, tagline, hotline and the other public details (empty = the company profile), colour. Every member sees it; owners and
// admins change it. The products ticked "Hiện trên gian hàng" are listed on it.
public sealed partial class ProductsController
{
    [HttpGet]
    public async Task<IActionResult> Store([FromServices] ILogoStore logos)
    {
        if (await Current() is not { } m) return SelectCustomer();
        var store = await stores.GetAsync(m.CustomerId, m.Name);
        return View(await StoreVm(m, store, Input(store), logos));
    }

    [HttpPost]
    public async Task<IActionResult> Store(StorefrontInput input, IFormFile? banner, bool removeBanner, [FromServices] ILogoStore logos)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        var current = await stores.GetAsync(m.CustomerId, m.Name);
        input.Slug = (input.Slug ?? "").Trim().ToLowerInvariant();
        if (!StoreSlug.IsValid(input.Slug)) ModelState.AddModelError(nameof(input.Slug), StoreSlug.Error);
        var (image, error) = await StandeeBanner.ReadAsync(banner, clock.GetUtcNow().UtcDateTime, HttpContext.RequestAborted);
        if (error is not null) ModelState.AddModelError("banner", error);
        if (ModelState.IsValid)
        {
            static string? Text(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
            var saved = current with
            {
                Slug = input.Slug, IsOn = input.IsOn, DisplayName = Text(input.DisplayName), Tagline = Text(input.Tagline), Intro = Text(input.Intro),
                Address = Text(input.Address), Hotline = Text(input.Hotline), Email = Text(input.Email), Website = Link(input.Website), Facebook = Link(input.Facebook),
                AccentColor = BankStandee.Color(input.AccentColor, BankStandee.DefaultAccent)
            };
            if (await stores.SaveAsync(saved, Actor))
            {
                if (image is not null) await stores.SaveBannerAsync(m.CustomerId, image, Actor);
                else if (removeBanner) await stores.RemoveBannerAsync(m.CustomerId, Actor);
                Flash(saved.IsOn ? "Đã lưu và mở trang gian hàng." : "Đã lưu trang gian hàng (đang tắt).");
                return RedirectToAction(nameof(Store));
            }
            ModelState.AddModelError(nameof(input.Slug), "Đường dẫn này đã có gian hàng khác dùng. Vui lòng chọn đường dẫn khác.");
        }
        Response.StatusCode = StatusCodes.Status400BadRequest;
        return View(await StoreVm(m, current, input, logos));
    }

    [HttpGet]
    public async Task<IActionResult> StoreBanner()
    {
        if (await Current() is not { } m) return SelectCustomer();
        return await stores.BannerAsync(m.CustomerId) is { } image ? PayController.LogoFile(this, image) : NotFound();
    }

    private async Task<StorefrontVm> StoreVm(CustomerMembership m, Storefront store, StorefrontInput input, ILogoStore logos)
    {
        var all = await products.ProductsAsync(m.CustomerId);
        var logo = await logos.LogoVersionAsync(m.CustomerId, null) is DateTime at ? LogoImage.Version(at) : null;
        return new StorefrontVm(m, CanManage(m), input, store.BannerAt, logo, store.IsOn ? StoreUrl(store.Slug) : null,
            all.Count(p => p.IsActive && p.ShowInStore), all.Count(p => p.IsActive));
    }

    private static StorefrontInput Input(Storefront s) => new()
    {
        IsOn = s.IsOn, Slug = s.Slug, DisplayName = s.DisplayName, Tagline = s.Tagline, Intro = s.Intro, Address = s.Address, Hotline = s.Hotline,
        Email = s.Email, Website = s.Website, Facebook = s.Facebook, AccentColor = s.AccentColor
    };

    /// <summary>A web link as typed, with https:// added when the scheme is missing; anything that is not http(s) is dropped.</summary>
    internal static string? Link(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = value.Trim();
        if (!v.Contains("://", StringComparison.Ordinal)) v = "https://" + v;
        return Uri.TryCreate(v, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? uri.ToString() : null;
    }

    /// <summary>The storefront's public address (app.hoadontudong.vn), as printed on the QR.</summary>
    private string StoreUrl(string slug) =>
        TAPortal.Integrations.Notifications.PublicPayLinks.Url(HttpContext.RequestServices.GetService<IConfiguration>(), Url.Action("Index", "Storefront", new { slug }))
        ?? "/gian-hang/" + slug;
}
