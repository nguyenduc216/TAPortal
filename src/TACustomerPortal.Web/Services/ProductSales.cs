using System.Text.RegularExpressions;
using TACustomerPortal.Web.Controllers;
using TACustomerPortal.Web.Models;
using TAPortal.Integrations;
using TAPortal.Integrations.Notifications;
using TAPortal.Integrations.Tingee;
using TAPortal.Shared;

namespace TACustomerPortal.Web.Services;

/// <summary>What the buyer typed on a product's sale page (operator 2026-12-03); only the Zalo phone is required.</summary>
public sealed class SaleInput
{
    public int Quantity { get; set; } = 1;
    public string? TaxCode { get; set; }
    public string? Name { get; set; }
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    /// <summary>Operator 2026-12-03: a package product only: the sign-in name of the Hóa đơn tự động account made after payment.</summary>
    public string? Username { get; set; }
    /// <summary>
    /// Operator 2026-12-04: "Xuất hóa đơn điện tử" ticked = issue the invoice once paid; not ticked = only a draft, and the order
    /// and its history say the buyer chose no invoice. False when absent from the post (an unticked box sends nothing); the
    /// page shows it ticked.
    /// </summary>
    public bool IssueInvoice { get; set; }
}

/// <summary>The order made for a buyer: its payment page token, and whether the QR picture reached the buyer's Zalo.</summary>
public sealed record SaleResult(string? PayToken, string? OrderNo, bool ZaloSent, string? Error, IReadOnlyDictionary<string, string>? FieldErrors = null, Guid? OrderId = null);

/// <summary>
/// A product's sale page (operator 2026-12-03): the buyer gives at least the Zalo phone; the seller's own customer with that
/// phone is used, else a new customer is saved (tax code: household or business; otherwise an individual). The order for the
/// product is made with the payment QR at once (one open order per buyer and product for 30 minutes, so a refresh or a
/// double tap does not make another), and the QR picture is sent to the buyer's Zalo through the system Zalo OA.
/// </summary>
public sealed partial class ProductSales(IPaymentStore store, IOrderPageStore pages, OrderPayments payments, IOrderInvoiceStore invoices,
    ITaxCodeLookup taxLookup, IServiceProvider services, TimeProvider clock, ILogger<ProductSales> logger)
{
    /// <summary>Recorded as the actor of what the sale page does (no staff member is involved).</summary>
    public static readonly Guid Actor = new("5a1e0000-0000-4000-8000-00000000a11e");
    public const int MaxQuantity = 999;
    public static readonly TimeSpan ReuseWindow = TimeSpan.FromMinutes(30);

    [GeneratedRegex("^0[0-9]{9}$")]
    private static partial Regex MobilePhone();

    public static string? Phone(string? raw)
    {
        var digits = new string((raw ?? "").Where(char.IsAsciiDigit).ToArray());
        if (digits.StartsWith("84", StringComparison.Ordinal) && digits.Length == 11) digits = "0" + digits[2..];
        return MobilePhone().IsMatch(digits) ? digits : null;
    }

    public async Task<SaleResult> BuyAsync(SaleProduct sale, SaleInput input, CancellationToken ct)
    {
        var errors = new Dictionary<string, string>();
        var phone = Phone(input.Phone);
        if (phone is null) errors[nameof(SaleInput.Phone)] = "Nhập số điện thoại Zalo gồm 10 chữ số, bắt đầu bằng 0.";
        var tax = TaxCodeRules.Normalize(input.TaxCode);
        if (tax is not null && !TaxCodeRules.IsValid(tax)) errors[nameof(SaleInput.TaxCode)] = "Mã số thuế gồm 10 hoặc 12 chữ số (chi nhánh: 10 chữ số-3 chữ số).";
        if (input.Quantity is < 1 or > MaxQuantity) errors[nameof(SaleInput.Quantity)] = $"Số lượng từ 1 đến {MaxQuantity}.";
        var email = string.IsNullOrWhiteSpace(input.Email) ? null : input.Email.Trim();
        if (email is not null && !NotificationCatalog.Mail(email)) errors[nameof(SaleInput.Email)] = "Email chưa đúng định dạng.";
        if (errors.Count > 0) return new(null, null, false, null, errors);

        var customerId = sale.CustomerId;
        var product = sale.Product;
        if (await store.MerchantIdAsync(customerId) is not long merchantId) return new(null, null, false, "Người bán chưa sẵn sàng nhận thanh toán. Vui lòng liên hệ người bán.");
        var banks = (await store.BankAccountsAsync(customerId)).Where(b => b.IsActive && b.ReceiveAccount is not null).ToList();
        if ((banks.FirstOrDefault(b => b.IsDefault) ?? banks.FirstOrDefault()) is not { } bank) return new(null, null, false, "Người bán chưa có tài khoản nhận tiền. Vui lòng liên hệ người bán.");

        var contact = await BuyerAsync(customerId, phone!, tax, input, email, product.Name, ct);
        if (contact is null) return new(null, null, false, "Chưa lưu được thông tin người mua. Vui lòng thử lại.");

        // One open order per buyer and product for a while: a refresh or a second tap shows the same order.
        var now = clock.GetUtcNow().UtcDateTime;
        var order = (await store.OrdersAsync(customerId))
            .Where(o => o.ContactId == contact.Id && o.Description == product.Name && o.CreatedAt >= now - ReuseWindow
                && OrderMath.EffectiveStatus(o, now) is OrderStatus.Awaiting && o.PaidAmount == 0)
            .OrderByDescending(o => o.CreatedAt).FirstOrDefault();
        // Operator 2026-12-04: the buyer's "Xuất hóa đơn điện tử" box decides how the invoice is made once paid: ticked = issued
        // (signed), not ticked = a draft only. A reused order must carry the same choice, else a new order is made.
        var mode = input.IssueInvoice ? InvoiceIssueModes.Signed : InvoiceIssueModes.Draft;
        if (order is not null) order = await store.OrderAsync(customerId, order.Id);
        if (order is not null && order.InvoiceIssueMode != mode) order = null;
        if (order is null)
        {
            var settings = await store.SettingsAsync(customerId);
            var line = OrderMath.LineWithTax(1, product.Name, product.UnitName, input.Quantity, DemoVideoPrice.For(product.Id, product.SalePriceWithTax, now), product.TaxRateCode) with { ProductId = product.Id };
            var created = await store.CreateOrderAsync(customerId, new NewOrder(contact.Id, bank.Id, product.Name, settings.DefaultQrExpireMinutes, true, [line],
                PricesIncludeTax: true, InvoiceIssueMode: mode), Actor);
            await store.AddOrderEventAsync(new OrderEvent(customerId, created.Id, OrderEventKinds.SalePage, Actor: "Khách tự đặt qua trang bán hàng",
                Recipient: phone, Content: $"{product.Name} × {input.Quantity}"));
            await store.AddOrderEventAsync(new OrderEvent(customerId, created.Id, input.IssueInvoice ? OrderEventKinds.BuyerWantsInvoice : OrderEventKinds.BuyerNoInvoice,
                Actor: "Khách tự đặt qua trang bán hàng", Recipient: phone, Content: InvoiceChoiceNote(input.IssueInvoice)));
            order = await store.OrderAsync(customerId, created.Id);
            if (order is null) return new(null, null, false, "Chưa tạo được đơn hàng. Vui lòng thử lại.");
            var qr = await payments.IssueQrAsync(customerId, merchantId, order, bank, Actor);
            if (qr.Error is not null) logger.LogWarning("SALE_PAGE_QR_FAILED order {OrderNo}: {Error}", order.OrderNo, qr.Error);
            order = qr.Order;
            // Operator 2026-12-04: the seller's devices get a push for a new order (once, when it is made; a reused order sends none).
            // Never blocks or fails the buyer's order: short timeout, errors only logged.
            if (services.GetService<CustomerPushSender>() is { } push)
            {
                try
                {
                    using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    limit.CancelAfter(TimeSpan.FromSeconds(8));
                    await push.SendAsync(customerId, CustomerPushSender.ForNewOrder(order.Id, order.OrderNo, contact.Name, $"{product.Name} × {input.Quantity}", order.Amount), ct: limit.Token);
                }
                catch (Exception ex) when (!ct.IsCancellationRequested) { logger.LogWarning(ex, "SALE_PAGE_PUSH_FAILED order {OrderNo}", order.OrderNo); }
            }
        }

        var token = await pages.TokenAsync(customerId, order.Id);
        var zaloSent = false;
        if (order.QrPayload is not null && services.GetService<ZaloOaChat>() is { } chat)
        {
            try
            {
                zaloSent = await chat.SendOrderQrAsync(customerId, order.Id, [phone], QrPicture.Version(order.QrPayload, OrderMath.EffectiveStatus(order, now)), ct,
                    null, "Khách tự đặt qua trang bán hàng") is null;
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogWarning(ex, "SALE_PAGE_ZALO_FAILED order {OrderNo}", order.OrderNo); }
        }
        return new(token, order.OrderNo, zaloSent, null, null, order.Id);
    }

    /// <summary>What the order and its history say about the buyer's "Xuất hóa đơn điện tử" choice (operator 2026-12-04).</summary>
    public static string InvoiceChoiceNote(bool issue) => issue
        ? "Người mua chọn xuất hóa đơn điện tử: hóa đơn được xuất ngay khi thanh toán đủ."
        : "Người mua chọn KHÔNG xuất hóa đơn: khi thanh toán đủ, hệ thống chỉ tạo hóa đơn nháp, không phát hành.";

    /// <summary>The seller's own active customer with this phone (as phone or Zalo), to fill the form from a verified OA link.</summary>
    public async Task<Contact?> KnownBuyerAsync(Guid customerId, string? phone) =>
        Phone(phone) is string p ? (await store.ContactsAsync(customerId)).FirstOrDefault(c => c.IsActive && (Phone(c.Phone) == p || Phone(c.Zalo) == p)) : null;

    /// <summary>The seller's own active customer with this phone (as phone or Zalo); else a new one from what the buyer typed.</summary>
    private async Task<Contact?> BuyerAsync(Guid customerId, string phone, string? tax, SaleInput input, string? email, string productName, CancellationToken ct)
    {
        var contacts = await store.ContactsAsync(customerId);
        var known = contacts.FirstOrDefault(c => c.IsActive && (Phone(c.Phone) == phone || Phone(c.Zalo) == phone));
        if (known is not null) return known;

        var name = string.IsNullOrWhiteSpace(input.Name) ? null : input.Name.Trim();
        var address = string.IsNullOrWhiteSpace(input.Address) ? null : input.Address.Trim();
        if (tax is not null && (name is null || address is null))
        {
            try
            {
                if ((await taxLookup.LookupAsync(tax, ct)).Info is { } info) { name ??= info.Name; address ??= info.Address; }
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogInformation(ex, "Sale page tax lookup not read."); }
        }
        var type = tax is null ? BuyerTypes.Individual : tax.Length == 12 ? BuyerTypes.Household : BuyerTypes.Business;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var code = ContactsController.NextCode(attempt == 0 ? contacts : await store.ContactsAsync(customerId));
            var contact = new Contact(Guid.Empty, code, Cut(name ?? OrderInvoiceRules.PlaceholderName(phone), 250), tax is null ? null : Cut(name, 400), tax, phone, email, Cut(address, 1000),
                $"Tự tạo từ trang bán hàng ({Cut(productName, 200)})", true, BuyerType: type, Zalo: phone);
            if (await store.SaveContactAsync(customerId, contact, Actor))
                return (await store.ContactsAsync(customerId)).FirstOrDefault(c => c.Code == code);
        }
        return null;
    }

    private static string? Cut(string? v, int max) => v is null ? null : v.Length <= max ? v : v[..max];
}

/// <summary>TEMPORARY (operator 2026-12-06): video demo of ordering through the Zalo OA. Only T.A's "Gói Cơ bản" (shown at its real
/// price on the storefront and sale page) is ordered at 50.000 đ, so the recorded transfer, payment and real invoice are 50.000 đ.
/// Ends by itself on 2026-12-09 00:00 (UTC+7); remove this class and its one call once the video is recorded.</summary>
public static class DemoVideoPrice
{
    public static readonly Guid ProductId = new("E7F29EDF-A9EE-F111-9C4B-509A4C52AB53");
    public static readonly DateTime UntilUtc = new(2026, 12, 8, 17, 0, 0, DateTimeKind.Utc);
    public const decimal Price = 50_000m;

    public static decimal For(Guid productId, decimal price, DateTime nowUtc) => productId == ProductId && nowUtc < UntilUtc ? Price : price;
}
