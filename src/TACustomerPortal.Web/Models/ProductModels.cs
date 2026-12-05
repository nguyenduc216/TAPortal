using System.ComponentModel.DataAnnotations;
using TACustomerPortal.Web.Services;

namespace TACustomerPortal.Web.Models;

/// <summary>Store: the company's storefront (operator 2026-12-05); StoreUrl: its public address once it is saved and open.</summary>
public sealed record ProductsVm(CustomerMembership Customer, bool CanManage, IReadOnlyList<Product> Products, Storefront? Store = null, string? StoreUrl = null);

/// <summary>Edit page: the form plus, for an existing product, the customers that have their own price for it.</summary>
public sealed record ProductEditVm(ProductInput Input, string? ImageVersion, IReadOnlyList<BuyerPrice> Prices, string? SaleUrl = null, IReadOnlyList<ProductPicture>? Pictures = null)
{
    /// <summary>Operator 2026-12-05: at most this many extra pictures per product (besides the main one).</summary>
    public const int MaxPictures = 8;
}

public sealed class ProductInput
{
    public Guid Id { get; set; }

    [Required(ErrorMessage = "Nhập tên sản phẩm.")]
    [StringLength(500, ErrorMessage = "Tên sản phẩm tối đa 500 ký tự.")]
    public string Name { get; set; } = "";

    [StringLength(50, ErrorMessage = "Đơn vị tính tối đa 50 ký tự.")]
    public string? UnitName { get; set; }

    /// <summary>Reference price, whole dong; including VAT when <see cref="PriceIncludesTax"/>.</summary>
    [Required(ErrorMessage = "Nhập đơn giá.")]
    [Range(typeof(decimal), "0", "100000000000", ErrorMessage = "Đơn giá từ 0 đến 100 tỷ đồng.")]
    public decimal? Price { get; set; }

    public string TaxRate { get; set; } = "0";

    /// <summary>"Đơn giá đã gồm VAT": a new product starts from Cài đặt thanh toán (operator 2026-12-01).</summary>
    public bool PriceIncludesTax { get; set; } = true;

    public bool IsActive { get; set; } = true;

    /// <summary>Operator 2026-12-03: details shown on the product's sale page.</summary>
    [StringLength(2000, ErrorMessage = "Mô tả tối đa 2000 ký tự.")]
    public string? Description { get; set; }

    /// <summary>
    /// Operator 2026-12-03: "QR và trang bán hàng" ticked: the product has its sale page and QR. For the company sharing the
    /// system Zalo OA (T.A) these products are also the OA's step-2 choices.
    /// </summary>
    public bool SalePageOn { get; set; }

    /// <summary>Operator 2026-12-05: listed on the company's storefront (turns the sale page on, which the storefront links to).</summary>
    public bool ShowInStore { get; set; }

    /// <summary>Operator 2026-12-05: promotional price, whole dong, same VAT basis as <see cref="Price"/>; empty = no promotion.</summary>
    [Range(typeof(decimal), "0", "100000000000", ErrorMessage = "Giá khuyến mãi từ 0 đến 100 tỷ đồng.")]
    public decimal? PromoPrice { get; set; }

    [StringLength(100, ErrorMessage = "Nhãn khuyến mãi tối đa 100 ký tự.")]
    public string? PromoLabel { get; set; }

    /// <summary>Operator 2026-12-05: the product's group; the storefront shows one section per group.</summary>
    [StringLength(100, ErrorMessage = "Nhóm sản phẩm tối đa 100 ký tự.")]
    public string? GroupName { get; set; }

    /// <summary>Order on the storefront, smaller first; groups follow their first product.</summary>
    [Range(0, 9999, ErrorMessage = "Thứ tự từ 0 đến 9999.")]
    public int StoreSort { get; set; }
}

/// <summary>Storefront settings page (operator 2026-12-05).</summary>
public sealed record StorefrontVm(CustomerMembership Customer, bool CanManage, StorefrontInput Input, DateTime? BannerAt, string? LogoVersion, string? StoreUrl,
    int ListedCount, int ProductCount);

public sealed class StorefrontInput
{
    public bool IsOn { get; set; }

    [Required(ErrorMessage = "Nhập đường dẫn gian hàng.")]
    [StringLength(StoreSlug.MaxLength, ErrorMessage = StoreSlug.Error)]
    public string Slug { get; set; } = "";

    [StringLength(200, ErrorMessage = "Tên gian hàng tối đa 200 ký tự.")] public string? DisplayName { get; set; }
    [StringLength(200, ErrorMessage = "Khẩu hiệu tối đa 200 ký tự.")] public string? Tagline { get; set; }
    [StringLength(2000, ErrorMessage = "Giới thiệu tối đa 2000 ký tự.")] public string? Intro { get; set; }
    [StringLength(300, ErrorMessage = "Địa chỉ tối đa 300 ký tự.")] public string? Address { get; set; }
    [StringLength(60, ErrorMessage = "Hotline tối đa 60 ký tự.")] public string? Hotline { get; set; }
    [StringLength(100, ErrorMessage = "Email tối đa 100 ký tự."), EmailAddress(ErrorMessage = "Email không hợp lệ.")] public string? Email { get; set; }
    [StringLength(300, ErrorMessage = "Website tối đa 300 ký tự.")] public string? Website { get; set; }
    [StringLength(300, ErrorMessage = "Link Facebook tối đa 300 ký tự.")] public string? Facebook { get; set; }
    public string? AccentColor { get; set; }
}
