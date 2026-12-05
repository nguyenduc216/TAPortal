using Microsoft.AspNetCore.Mvc;
using TACustomerPortal.Web.Models;
using TACustomerPortal.Web.Security;
using TACustomerPortal.Web.Services;
using TAPortal.Integrations.Branding;

namespace TACustomerPortal.Web.Controllers;

// Product catalogue of the company (operator request 2026-11-09): name, image, reference price including VAT, tax rate,
// status. Products are picked on the order form; prices agreed with a customer are kept per customer (IProductStore).
// Products are deactivated, never deleted, because order lines keep pointing at them.
public sealed partial class ProductsController(ICurrentCustomerContext customer, IProductStore products, IPaymentStore payments, IStorefrontStore stores, TimeProvider clock) : CustomerAreaController(customer)
{
    public async Task<IActionResult> Index()
    {
        if (await Current() is not { } m) return SelectCustomer();
        // Operator 2026-12-05: the storefront card on top of the list (its link while it is open).
        var store = await stores.GetAsync(m.CustomerId, m.Name);
        return View(new ProductsVm(m, CanManage(m), await products.ProductsAsync(m.CustomerId), store, store.IsOn ? StoreUrl(store.Slug) : null));
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        // "Đơn giá đã gồm VAT" starts as Cài đặt thanh toán says (operator 2026-12-01).
        var input = new ProductInput { PriceIncludesTax = (await payments.SettingsAsync(m.CustomerId)).PricesIncludeTaxDefault };
        await SetOaAsync(m);
        return View("Edit", new ProductEditVm(input, null, []));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(Guid id)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        if (await products.ProductAsync(m.CustomerId, id) is not { } p) return NotFound();
        var input = new ProductInput { Id = p.Id, Name = p.Name, UnitName = p.UnitName, Price = p.Price, PriceIncludesTax = p.PriceIncludesTax, TaxRate = p.TaxRateCode, IsActive = p.IsActive,
            Description = p.Description, SalePageOn = p.SalePageOn, ShowInStore = p.ShowInStore, PromoPrice = p.PromoPrice, PromoLabel = p.PromoLabel,
            GroupName = p.GroupName, StoreSort = p.StoreSort };
        await SetOaAsync(m);
        return View(new ProductEditVm(input, Version(p), await products.ProductPricesAsync(m.CustomerId, id), p.SalePageOn ? await SaleUrlAsync(m.CustomerId, id) : null,
            await products.PicturesAsync(m.CustomerId, id)));
    }

    [HttpPost]
    public Task<IActionResult> Create(ProductInput input, IFormFile? image, List<IFormFile>? pictures) { input.Id = Guid.Empty; return Save(input, image, false, pictures, null); }

    [HttpPost]
    public Task<IActionResult> Edit(Guid id, ProductInput input, IFormFile? image, bool removeImage, List<IFormFile>? pictures, List<Guid>? removePictures)
    { input.Id = id; return Save(input, image, removeImage, pictures, removePictures); }

    private async Task<IActionResult> Save(ProductInput input, IFormFile? image, bool removeImage, List<IFormFile>? pictureFiles, List<Guid>? removePictures)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        var existing = input.Id == Guid.Empty ? null : await products.ProductAsync(m.CustomerId, input.Id);
        if (input.Id != Guid.Empty && existing is null) return NotFound();
        var (picture, imageError) = await LogoUpload.ReadAsync(image, clock.GetUtcNow().UtcDateTime, HttpContext.RequestAborted);
        if (imageError is not null) ModelState.AddModelError("Image", imageError.Replace("Logo", "Ảnh sản phẩm", StringComparison.Ordinal));
        if (!OrderMath.IsTaxRate(input.TaxRate)) ModelState.AddModelError(nameof(input.TaxRate), "Thuế suất không hợp lệ.");
        if (input.Price is decimal price && decimal.Truncate(price) != price) ModelState.AddModelError(nameof(input.Price), "Đơn giá là số đồng (không lẻ).");
        // Operator 2026-12-05: a promotion is a lower price, whole dong, on the same VAT basis as the price.
        if (input.PromoPrice is decimal promo)
        {
            if (decimal.Truncate(promo) != promo) ModelState.AddModelError(nameof(input.PromoPrice), "Giá khuyến mãi là số đồng (không lẻ).");
            else if (input.Price is decimal full && promo >= full) ModelState.AddModelError(nameof(input.PromoPrice), "Giá khuyến mãi phải thấp hơn đơn giá.");
        }
        // Extra pictures: each as the main picture (PNG/JPG/WEBP, 1 MB), at most ProductEditVm.MaxPictures in all.
        var current = existing is null ? [] : await products.PicturesAsync(m.CustomerId, existing.Id);
        var removing = (removePictures ?? []).Where(id => current.Any(c => c.Id == id)).Distinct().ToList();
        var adding = new List<TAPortal.Integrations.Branding.LogoImage>();
        foreach (var file in (pictureFiles ?? []).Where(f => f is { Length: > 0 }))
        {
            var (picture2, error2) = await LogoUpload.ReadAsync(file, clock.GetUtcNow().UtcDateTime, HttpContext.RequestAborted);
            if (error2 is not null) { ModelState.AddModelError("Pictures", $"{file.FileName}: {error2.Replace("Logo", "Ảnh", StringComparison.Ordinal)}"); continue; }
            if (picture2 is not null) adding.Add(picture2);
        }
        if (current.Count - removing.Count + adding.Count > ProductEditVm.MaxPictures)
            ModelState.AddModelError("Pictures", $"Mỗi sản phẩm có tối đa {ProductEditVm.MaxPictures} ảnh phụ (ngoài ảnh chính).");
        if (!ModelState.IsValid)
        {
            Response.StatusCode = StatusCodes.Status400BadRequest;
            await SetOaAsync(m);
            return View("Edit", new ProductEditVm(input, existing is null ? null : Version(existing), existing is null ? [] : await products.ProductPricesAsync(m.CustomerId, existing.Id),
                existing is { SalePageOn: true } ? await SaleUrlAsync(m.CustomerId, existing.Id) : null, current));
        }
        // The storefront links each product to its sale page, so a product on the storefront has one.
        if (input.ShowInStore) input.SalePageOn = true;
        var product = new Product(input.Id, input.Name.Trim(), string.IsNullOrWhiteSpace(input.UnitName) ? null : input.UnitName.Trim(), input.Price!.Value, input.TaxRate, input.IsActive, null,
            PriceIncludesTax: input.PriceIncludesTax, Description: string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim(),
            SalePageOn: input.SalePageOn, ShowInStore: input.ShowInStore, PromoPrice: input.PromoPrice,
            PromoLabel: string.IsNullOrWhiteSpace(input.PromoLabel) ? null : input.PromoLabel.Trim(),
            GroupName: string.IsNullOrWhiteSpace(input.GroupName) ? null : input.GroupName.Trim(), StoreSort: input.StoreSort);
        var id = await products.SaveProductAsync(m.CustomerId, product, picture, removeImage, Actor);
        if (id != Guid.Empty) await products.SavePicturesAsync(m.CustomerId, id, adding, removing, Actor);
        // Ticking "QR và trang bán hàng" makes the link and QR at once and comes back to them (operator 2026-12-03).
        if (product.SalePageOn && id != Guid.Empty)
        {
            await products.SaleTokenAsync(m.CustomerId, id);
            Flash(input.Id == Guid.Empty ? $"Đã thêm sản phẩm {product.Name} và tạo trang bán hàng." : $"Đã cập nhật sản phẩm {product.Name}.");
            return RedirectToAction(nameof(Edit), new { id });
        }
        Flash(input.Id == Guid.Empty ? $"Đã thêm sản phẩm {product.Name}." : $"Đã cập nhật sản phẩm {product.Name}.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> SetActive(Guid id, [FromForm] bool active)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        if (await products.ProductAsync(m.CustomerId, id) is not { } p) return NotFound();
        await products.SetActiveAsync(m.CustomerId, id, active, Actor);
        Flash(active ? $"Đã mở bán lại {p.Name}." : $"Đã ngừng bán {p.Name}. Đơn hàng cũ vẫn giữ thông tin.");
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Removes the price agreed with one customer: that customer is back on the catalogue price.</summary>
    [HttpPost]
    public async Task<IActionResult> RemovePrice(Guid id, Guid buyerId)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        if (await products.ProductAsync(m.CustomerId, id) is null) return NotFound();
        await products.RemoveBuyerPriceAsync(m.CustomerId, buyerId, id);
        Flash("Đã xóa giá riêng. Khách hàng này sẽ dùng giá trong danh mục.");
        return RedirectToAction(nameof(Edit), new { id });
    }

    [HttpGet]
    public async Task<IActionResult> Image(Guid id)
    {
        if (await Current() is not { } m) return SelectCustomer();
        return await products.ImageAsync(m.CustomerId, id) is { } image ? PayController.LogoFile(this, image) : NotFound();
    }

    /// <summary>An extra picture of a product (staff view, edit page).</summary>
    [HttpGet]
    public async Task<IActionResult> Picture(Guid id, Guid pictureId)
    {
        if (await Current() is not { } m) return SelectCustomer();
        return await products.PictureAsync(m.CustomerId, id, pictureId) is { } image ? PayController.LogoFile(this, image) : NotFound();
    }

    private static string? Version(Product p) => p.ImageAt is DateTime at ? LogoImage.Version(at) : null;

    /// <summary>Whether this company shares the system Zalo OA (T.A itself): its products with the sale page on are the OA's step-2 choices.</summary>
    private async Task SetOaAsync(CustomerMembership m)
    {
        ViewData["SharesOa"] = await SharesOaAsync(m);
        // Operator 2026-12-05: the groups already used, offered when typing the product's group.
        ViewData["Groups"] = (await products.ProductsAsync(m.CustomerId)).Select(p => p.GroupName).OfType<string>().Distinct(StringComparer.CurrentCultureIgnoreCase)
            .Order(StringComparer.CurrentCulture).ToList();
    }

    private async Task<bool> SharesOaAsync(CustomerMembership m)
    {
        if (m.TaxCode is null || HttpContext.RequestServices.GetService<TAPortal.Integrations.Notifications.NotificationSettings>() is not { } settings) return false;
        try { return (await settings.SharedTaxCodesAsync(HttpContext.RequestAborted)).Contains(m.TaxCode.Trim()); }
        catch (Exception ex) when (ex is not OperationCanceledException) { return false; }
    }

    /// <summary>
    /// Operator 2026-12-03: the product's own sale page (/sp/{token}) and its QR, made once for the product; the link always
    /// uses the public address (app.hoadontudong.vn).
    /// </summary>
    private async Task<string?> SaleUrlAsync(Guid customerId, Guid productId) =>
        await products.SaleTokenAsync(customerId, productId) is string token
            ? TAPortal.Integrations.Notifications.PublicPayLinks.Url(HttpContext.RequestServices.GetService<IConfiguration>(), Url.Action("Index", "Sale", new { token }))
            : null;
}
