using System.ComponentModel.DataAnnotations;
using TACustomerPortal.Web.Services;

namespace TACustomerPortal.Web.Models;

public sealed record ProductsVm(CustomerMembership Customer, bool CanManage, IReadOnlyList<Product> Products);

/// <summary>Edit page: the form plus, for an existing product, the customers that have their own price for it.</summary>
public sealed record ProductEditVm(ProductInput Input, string? ImageVersion, IReadOnlyList<BuyerPrice> Prices, string? SaleUrl = null);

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

    /// <summary>
    /// Operator 2026-12-03 (T.A only, the company sharing the system Zalo OA): the service package activated on the buyer's
    /// Hóa đơn tự động account once the order is paid.
    /// </summary>
    public Guid? ServicePackageId { get; set; }
}
