using Microsoft.AspNetCore.Mvc;
using TACustomerPortal.Web.Models;
using TACustomerPortal.Web.Security;
using TACustomerPortal.Web.Services;
using TAPortal.Integrations.Branding;

namespace TACustomerPortal.Web.Controllers;

// Product catalogue of the company (operator request 2026-11-09): name, image, reference price including VAT, tax rate,
// status. Products are picked on the order form; prices agreed with a customer are kept per customer (IProductStore).
// Products are deactivated, never deleted, because order lines keep pointing at them.
public sealed class ProductsController(ICurrentCustomerContext customer, IProductStore products, IPaymentStore payments, TimeProvider clock) : CustomerAreaController(customer)
{
    public async Task<IActionResult> Index()
    {
        if (await Current() is not { } m) return SelectCustomer();
        return View(new ProductsVm(m, CanManage(m), await products.ProductsAsync(m.CustomerId)));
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
            Description = p.Description, SalePageOn = p.SalePageOn, ServicePackageId = p.ServicePackageId };
        await SetOaAsync(m);
        return View(new ProductEditVm(input, Version(p), await products.ProductPricesAsync(m.CustomerId, id), p.SalePageOn ? await SaleUrlAsync(m.CustomerId, id) : null));
    }

    [HttpPost]
    public Task<IActionResult> Create(ProductInput input, IFormFile? image) { input.Id = Guid.Empty; return Save(input, image, false); }

    [HttpPost]
    public Task<IActionResult> Edit(Guid id, ProductInput input, IFormFile? image, bool removeImage) { input.Id = id; return Save(input, image, removeImage); }

    private async Task<IActionResult> Save(ProductInput input, IFormFile? image, bool removeImage)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        var existing = input.Id == Guid.Empty ? null : await products.ProductAsync(m.CustomerId, input.Id);
        if (input.Id != Guid.Empty && existing is null) return NotFound();
        var (picture, imageError) = await LogoUpload.ReadAsync(image, clock.GetUtcNow().UtcDateTime, HttpContext.RequestAborted);
        if (imageError is not null) ModelState.AddModelError("Image", imageError.Replace("Logo", "Ảnh sản phẩm", StringComparison.Ordinal));
        if (!OrderMath.IsTaxRate(input.TaxRate)) ModelState.AddModelError(nameof(input.TaxRate), "Thuế suất không hợp lệ.");
        if (input.Price is decimal price && decimal.Truncate(price) != price) ModelState.AddModelError(nameof(input.Price), "Đơn giá là số đồng (không lẻ).");
        if (!ModelState.IsValid)
        {
            Response.StatusCode = StatusCodes.Status400BadRequest;
            await SetOaAsync(m);
            return View("Edit", new ProductEditVm(input, existing is null ? null : Version(existing), existing is null ? [] : await products.ProductPricesAsync(m.CustomerId, existing.Id),
                existing is { SalePageOn: true } ? await SaleUrlAsync(m.CustomerId, existing.Id) : null));
        }
        var product = new Product(input.Id, input.Name.Trim(), string.IsNullOrWhiteSpace(input.UnitName) ? null : input.UnitName.Trim(), input.Price!.Value, input.TaxRate, input.IsActive, null,
            PriceIncludesTax: input.PriceIncludesTax, Description: string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim(),
            SalePageOn: input.SalePageOn, ServicePackageId: await PackageAsync(m, input.ServicePackageId));
        var id = await products.SaveProductAsync(m.CustomerId, product, picture, removeImage, Actor);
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

    private static string? Version(Product p) => p.ImageAt is DateTime at ? LogoImage.Version(at) : null;

    /// <summary>Whether this company shares the system Zalo OA (T.A itself): its products with the sale page on are the OA's step-2 choices.</summary>
    /// <summary>T.A's form also offers the service package a product sells (operator 2026-12-03).</summary>
    private async Task SetOaAsync(CustomerMembership m)
    {
        var shares = await SharesOaAsync(m);
        ViewData["SharesOa"] = shares;
        if (shares && HttpContext.RequestServices.GetService<TAPortal.Shared.IServicePackageStore>() is { } packages)
            ViewData["Packages"] = await packages.PackagesAsync(activeOnly: true);
    }

    /// <summary>The package a product sells: only T.A's (sharing the system OA) and only an active package.</summary>
    private async Task<Guid?> PackageAsync(CustomerMembership m, Guid? id)
    {
        if (id is not Guid pkg || !await SharesOaAsync(m) || HttpContext.RequestServices.GetService<TAPortal.Shared.IServicePackageStore>() is not { } packages) return null;
        return await packages.PackageAsync(pkg) is { IsActive: true } ? pkg : null;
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
