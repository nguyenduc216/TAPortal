using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TACustomerPortal.Web.Services;
using TAPortal.Integrations.Notifications;

namespace TACustomerPortal.Web.Controllers;

/// <summary>
/// SERVICE-PACKAGES phase 6 (operator 2026-12-03): the company API (plans with API), authenticated by the header X-Api-Key
/// of a workspace key: create an order with its QR, read an order, list orders. JSON in and out; no cookies, no antiforgery.
/// </summary>
[ApiController]
[AllowAnonymous]
[IgnoreAntiforgeryToken]
[Route("api/v1/orders")]
[Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("api")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class ApiOrdersController(IApiKeyStore keys, IPaymentStore store, OrderPayments payments, IOrderPageStore pages, IConfiguration configuration,
    TimeProvider clock) : ControllerBase
{
    public const int MaxLines = 50;

    public sealed class ApiOrderLine
    {
        public string? ItemName { get; set; }
        public string? UnitName { get; set; }
        public decimal Quantity { get; set; } = 1;
        public decimal UnitPrice { get; set; }
        public string? TaxRate { get; set; }
    }

    public sealed class ApiOrderRequest
    {
        public Guid? BankAccountId { get; set; }
        public string? Description { get; set; }
        public int? QrExpireMinutes { get; set; }
        public bool? AutoIssueInvoice { get; set; }
        public bool PricesIncludeTax { get; set; }
        public List<ApiOrderLine>? Lines { get; set; }
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] ApiOrderRequest? body)
    {
        if (await CallerAsync() is not { } caller) return Denied;
        if (body is null) return Error(400, "Thiếu nội dung JSON.");
        if (Validate(body) is { } error) return Error(400, error);
        if (await store.MerchantIdAsync(caller.CustomerId) is not long merchantId) return Error(409, "Doanh nghiệp chưa được kích hoạt dịch vụ thanh toán.");
        var banks = (await store.BankAccountsAsync(caller.CustomerId)).Where(b => b.IsActive && b.ReceiveAccount is not null).ToList();
        var bank = body.BankAccountId is Guid id ? banks.FirstOrDefault(b => b.Id == id) : banks.FirstOrDefault();
        if (bank is null) return Error(409, "Không có tài khoản nhận tiền đang hoạt động (hoặc bankAccountId không đúng).");
        var settings = await store.SettingsAsync(caller.CustomerId);
        var lines = body.Lines!.Select((l, i) => body.PricesIncludeTax
            ? OrderMath.LineWithTax(i + 1, l.ItemName!.Trim(), l.UnitName?.Trim(), l.Quantity, l.UnitPrice, l.TaxRate ?? "0")
            : OrderMath.Line(i + 1, l.ItemName!.Trim(), l.UnitName?.Trim(), l.Quantity, l.UnitPrice, l.TaxRate ?? "0")).ToList();
        if (lines.Sum(l => l.Total) <= 0) return Error(400, "Tổng tiền đơn hàng phải lớn hơn 0.");
        var minutes = body.QrExpireMinutes ?? settings.DefaultQrExpireMinutes;
        var created = await store.CreateOrderAsync(caller.CustomerId, new NewOrder(null, bank.Id, string.IsNullOrWhiteSpace(body.Description) ? null : body.Description.Trim(),
            minutes, body.AutoIssueInvoice ?? settings.AutoIssueInvoiceDefault, lines, body.PricesIncludeTax), caller.ActorId);
        var order = await store.OrderAsync(caller.CustomerId, created.Id);
        if (order is null) return Error(500, "Không đọc lại được đơn vừa tạo.");
        var result = await payments.ReplaceQrAsync(caller.CustomerId, merchantId, order, bank, minutes, caller.ActorId);
        return StatusCode(result.Error is null ? 201 : 202, await Json(caller, result.Order, result.Error));
    }

    [HttpGet("{key}")]
    public async Task<IActionResult> Get(string key)
    {
        if (await CallerAsync() is not { } caller) return Denied;
        var order = Guid.TryParse(key, out var id) ? await store.OrderAsync(caller.CustomerId, id)
            : (await store.OrdersAsync(caller.CustomerId)).FirstOrDefault(o => string.Equals(o.OrderNo, key, StringComparison.OrdinalIgnoreCase));
        return order is null ? Error(404, "Không tìm thấy đơn hàng.") : Ok(await Json(caller, order, null));
    }

    [HttpGet]
    public async Task<IActionResult> List(string? status, int take = 50)
    {
        if (await CallerAsync() is not { } caller) return Denied;
        var now = clock.GetUtcNow().UtcDateTime;
        var list = (await store.OrdersAsync(caller.CustomerId))
            .Where(o => status is null || string.Equals(OrderMath.EffectiveStatus(o, now), status, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(o => o.CreatedAt).Take(Math.Clamp(take, 1, 200))
            .Select(o => Summary(o, now)).ToList();
        return Ok(new { data = list });
    }

    public static string? Validate(ApiOrderRequest b)
    {
        if (b.Lines is not { Count: > 0 }) return "Đơn hàng cần ít nhất một dòng (lines).";
        if (b.Lines.Count > MaxLines) return $"Tối đa {MaxLines} dòng.";
        if (b.Description?.Trim().Length > 500) return "description tối đa 500 ký tự.";
        if (b.QrExpireMinutes is < 1 or > 43200) return "qrExpireMinutes từ 1 đến 43200.";
        for (var i = 0; i < b.Lines.Count; i++)
        {
            var l = b.Lines[i];
            if (string.IsNullOrWhiteSpace(l.ItemName) || l.ItemName.Trim().Length > 500) return $"Dòng {i + 1}: itemName bắt buộc, tối đa 500 ký tự.";
            if (l.UnitName?.Trim().Length > 50) return $"Dòng {i + 1}: unitName tối đa 50 ký tự.";
            if (l.Quantity <= 0 || l.Quantity > 1_000_000_000) return $"Dòng {i + 1}: quantity phải lớn hơn 0.";
            if (l.UnitPrice < 0 || l.UnitPrice > 100_000_000_000 || decimal.Truncate(l.UnitPrice) != l.UnitPrice) return $"Dòng {i + 1}: unitPrice là số đồng không âm, không lẻ.";
            if (!OrderMath.IsTaxRate(l.TaxRate ?? "0")) return $"Dòng {i + 1}: taxRate không hợp lệ.";
        }
        return null;
    }

    private IActionResult denied = new StatusCodeResult(401);
    private IActionResult Denied => denied;

    private async Task<ApiCaller?> CallerAsync()
    {
        var header = Request.Headers[ApiKeyRules.Header].FirstOrDefault()
            ?? (Request.Headers.Authorization.FirstOrDefault() is { } auth && auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? auth[7..] : null);
        var (result, caller) = await keys.AuthenticateAsync(header);
        denied = result switch
        {
            ApiAuthResult.NoFeature => Error(403, "Gói dịch vụ hiện tại không có API. Nâng lên gói Doanh nghiệp để dùng API."),
            _ => Error(401, "Khóa API không hợp lệ hoặc đã bị thu hồi (header X-Api-Key).")
        };
        return result == ApiAuthResult.Ok ? caller : null;
    }

    private ObjectResult Error(int status, string message) => StatusCode(status, new { error = message });

    private static object Summary(Order o, DateTime now) => new
    {
        id = o.Id, orderNo = o.OrderNo, amount = o.Amount, paidAmount = o.PaidAmount, remaining = o.Remaining, status = OrderMath.EffectiveStatus(o, now),
        description = o.Description, createdAt = o.CreatedAt, qrExpiresAt = o.ExpiresAt, invoiceNumber = o.InvoiceNumber
    };

    private async Task<object> Json(ApiCaller caller, Order o, string? qrError)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var status = OrderMath.EffectiveStatus(o, now);
        var token = await pages.TokenAsync(caller.CustomerId, o.Id);
        return new
        {
            id = o.Id, orderNo = o.OrderNo, amount = o.Amount, paidAmount = o.PaidAmount, remaining = o.Remaining, status,
            description = o.Description, createdAt = o.CreatedAt, qrExpiresAt = o.ExpiresAt, invoiceNumber = o.InvoiceNumber,
            qr = o.QrPayload is not null && status is OrderStatus.Awaiting or OrderStatus.Partial ? o.QrPayload : null,
            payUrl = token is null ? null : PublicPayLinks.Url(configuration, "/pay/" + token),
            lines = o.Lines.Select(l => new { l.LineNumber, l.ItemName, l.UnitName, l.Quantity, l.UnitPrice, taxRate = l.TaxRateCode, total = l.Total }),
            qrError = qrError is null ? null : PartnerText.Scrub(qrError)
        };
    }
}
