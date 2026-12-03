using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TACustomerPortal.Web.Services;
using TAPortal.Integrations.Notifications;
using TAPortal.Integrations.Tingee;

namespace TACustomerPortal.Web.Controllers;

/// <summary>
/// SERVICE-PACKAGES phase 6 follow-up (operator 2026-12-03): the company API for payment collections ("phiếu thu gộp"):
/// one QR for several unpaid orders of one buyer. Same rules as the "Thu gộp công nợ" page: the orders are the buyer's, still
/// owe money and are in no other open collection; the money is split over them in the given order.
/// </summary>
[ApiController]
[AllowAnonymous]
[IgnoreAntiforgeryToken]
[Route("api/v1/collections")]
[Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("api")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class ApiCollectionsController(IApiKeyStore keys, IPaymentStore store, IPaymentCollectionStore collections, CollectionPayments payments,
    IConfiguration configuration, TimeProvider clock) : ApiControllerBase(keys)
{
    public sealed class ApiCollectionRequest
    {
        /// <summary>The orders to collect, by order number or id, in the order the money pays them.</summary>
        public List<string>? Orders { get; set; }
        /// <summary>Amount asked; defaults to everything the orders still owe.</summary>
        public decimal? Amount { get; set; }
        public Guid? BankAccountId { get; set; }
        public string? Description { get; set; }
        public int? QrExpireMinutes { get; set; }
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] ApiCollectionRequest? body)
    {
        if (await CallerAsync() is not { } caller) return Denied;
        if (body is null) return Error(400, "Thiếu nội dung JSON.");
        if (Validate(body) is { } error) return Error(400, error);
        if (await store.MerchantIdAsync(caller.CustomerId) is not long merchantId) return Error(409, "Doanh nghiệp chưa được kích hoạt dịch vụ thanh toán.");
        var banks = (await store.BankAccountsAsync(caller.CustomerId)).Where(b => b.IsActive && b.ReceiveAccount is not null).ToList();
        var bank = body.BankAccountId is Guid id ? banks.FirstOrDefault(b => b.Id == id) : banks.FirstOrDefault();
        if (bank is null) return Error(409, "Không có tài khoản nhận tiền đang hoạt động (hoặc bankAccountId không đúng).");

        var now = clock.GetUtcNow().UtcDateTime;
        var all = await store.OrdersAsync(caller.CustomerId);
        var chosen = new List<Order>();
        foreach (var key in body.Orders!.Select(k => k.Trim()))
        {
            var o = Guid.TryParse(key, out var oid) ? all.FirstOrDefault(x => x.Id == oid) : all.FirstOrDefault(x => string.Equals(x.OrderNo, key, StringComparison.OrdinalIgnoreCase));
            if (o is null) return Error(404, $"Không tìm thấy đơn hàng {key}.");
            if (chosen.Any(x => x.Id == o.Id)) return Error(400, $"Đơn {o.OrderNo} bị lặp.");
            if (!CollectionMath.IsDebt(o, now)) return Error(409, $"Đơn {o.OrderNo} không còn nợ (đã thanh toán, đã hủy hoặc chưa có số tiền).");
            chosen.Add(o);
        }
        if (chosen.Select(o => o.ContactId).Distinct().ToList() is not [Guid contactId])
            return Error(409, "Các đơn trong một phiếu thu phải cùng một khách hàng (contactId), và đơn phải có khách hàng.");
        if (await store.ContactAsync(caller.CustomerId, contactId) is null) return Error(409, "Khách hàng của các đơn không còn tồn tại.");
        var open = await collections.OpenCollectionsByOrderAsync(caller.CustomerId);
        if (chosen.FirstOrDefault(o => open.ContainsKey(o.Id)) is { } busy) return Error(409, $"Đơn {busy.OrderNo} đã nằm trong phiếu thu {open[busy.Id].CollectionNo} đang mở.");
        var total = chosen.Sum(o => o.Remaining);
        var amount = body.Amount ?? total;
        if (amount > total) return Error(400, $"amount không được lớn hơn tổng còn nợ của các đơn ({total:0}).");

        var minutes = body.QrExpireMinutes ?? (await store.SettingsAsync(caller.CustomerId)).DefaultQrExpireMinutes;
        var created = await collections.CreateAsync(caller.CustomerId, new NewCollection(contactId, bank.Id, string.IsNullOrWhiteSpace(body.Description) ? null : body.Description.Trim(),
            amount, minutes, chosen.Select(o => o.Id).ToList()), caller.ActorId);
        if (created.Error is not null) return Error(409, created.Error);
        var collection = await collections.CollectionAsync(caller.CustomerId, created.Id);
        if (collection is null) return Error(500, "Không đọc lại được phiếu thu vừa tạo.");
        var (updated, qrError) = await payments.IssueQrAsync(caller.CustomerId, merchantId, collection, bank, minutes, caller.ActorId);
        return StatusCode(qrError is null ? 201 : 202, await Json(caller, updated, qrError));
    }

    [HttpGet("{key}")]
    public async Task<IActionResult> Get(string key)
    {
        if (await CallerAsync() is not { } caller) return Denied;
        var id = Guid.TryParse(key, out var g) ? g
            : (await collections.CollectionsAsync(caller.CustomerId)).FirstOrDefault(c => string.Equals(c.CollectionNo, key, StringComparison.OrdinalIgnoreCase))?.Id;
        var c = id is Guid cid ? await collections.CollectionAsync(caller.CustomerId, cid) : null;
        return c is null ? Error(404, "Không tìm thấy phiếu thu.") : Ok(await Json(caller, c, null));
    }

    [HttpGet]
    public async Task<IActionResult> List(string? status, int take = 50)
    {
        if (await CallerAsync() is not { } caller) return Denied;
        var now = clock.GetUtcNow().UtcDateTime;
        var list = (await collections.CollectionsAsync(caller.CustomerId))
            .Where(c => status is null || string.Equals(CollectionMath.EffectiveStatus(c, now), status, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(c => c.CreatedAt).Take(Math.Clamp(take, 1, 200))
            .Select(c => new
            {
                id = c.Id, collectionNo = c.CollectionNo, contactId = c.ContactId, amount = c.Amount, paidAmount = c.PaidAmount, remaining = c.Remaining,
                status = CollectionMath.EffectiveStatus(c, now), orderCount = c.OrderCount, description = c.Description, createdAt = Utc(c.CreatedAt), qrExpiresAt = Utc(c.ExpiresAt)
            }).ToList();
        return Ok(new { data = list });
    }

    public static string? Validate(ApiCollectionRequest b)
    {
        if (b.Orders is not { Count: > 0 } || b.Orders.Any(string.IsNullOrWhiteSpace)) return "Phiếu thu cần ít nhất một đơn hàng (orders: mã đơn hoặc id).";
        if (b.Orders.Count > CollectionsController.MaxOrders) return $"Tối đa {CollectionsController.MaxOrders} đơn trong một phiếu thu.";
        if (b.Amount is { } a && (a <= 0 || decimal.Truncate(a) != a)) return "amount là số đồng lớn hơn 0, không lẻ.";
        if (b.Description?.Trim().Length > 500) return "description tối đa 500 ký tự.";
        if (b.QrExpireMinutes is < 1 or > 43200) return "qrExpireMinutes từ 1 đến 43200.";
        return null;
    }

    private static DateTime? Utc(DateTime? d) => d is { } x ? DateTime.SpecifyKind(x, DateTimeKind.Utc) : null;

    private async Task<object> Json(ApiCaller caller, Collection c, string? qrError)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var status = CollectionMath.EffectiveStatus(c, now);
        var token = await collections.TokenAsync(caller.CustomerId, c.Id);
        return new
        {
            id = c.Id, collectionNo = c.CollectionNo, contactId = c.ContactId, amount = c.Amount, paidAmount = c.PaidAmount, remaining = c.Remaining, status,
            description = c.Description, createdAt = Utc(c.CreatedAt), qrExpiresAt = Utc(c.ExpiresAt),
            qr = c.QrPayload is not null && status is PaymentCollectionStatus.Awaiting or PaymentCollectionStatus.Partial ? c.QrPayload : null,
            payUrl = token is null ? null : PublicPayLinks.Url(configuration, "/pay/c/" + token),
            orders = c.Orders.OrderBy(o => o.Position).Select(o => new
            {
                id = o.OrderId, orderNo = o.OrderNo, position = o.Position, amount = o.Amount, paidAmount = o.PaidAmount, remaining = o.Remaining, status = o.Status, received = o.Allocated
            }),
            qrError = qrError is null ? null : PartnerText.Scrub(qrError)
        };
    }
}
