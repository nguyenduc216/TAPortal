using Microsoft.AspNetCore.Mvc;
using TACustomerPortal.Web.Security;
using TAPortal.Integrations.Notifications;

namespace TACustomerPortal.Web.Controllers;

/// <summary>
/// "Ứng dụng trên thiết bị" (operator 2026-11-30): the portal installed as an app and its push notifications. Every member may
/// turn notifications on for their own device in the company they are signed in to; the webhook site sends them with the
/// other payment notifications (NotificationDispatcher). Called by customer.js with the page's antiforgery token.
/// </summary>
public sealed class AppController(ICurrentCustomerContext customer, ICustomerPushStore pushes, CustomerPushSender sender) : CustomerAreaController(customer)
{
    /// <summary>The VAPID public key the browser subscribes with, and whether the account allows push at all.</summary>
    [HttpGet]
    public async Task<IActionResult> PushKey()
    {
        if (await Current() is null) return Unauthorized();
        var ct = HttpContext.RequestAborted;
        return Json(new { key = (await pushes.KeysAsync(ct)).PublicKey, enabled = await pushes.AccountEnabledAsync(Actor, ct), asked = await pushes.AskedAsync(Actor, ct) });
    }

    /// <summary>"Để sau" on the offer: remembered for the account, so no device asks again.</summary>
    [HttpPost]
    public async Task<IActionResult> PushAsked()
    {
        if (await Current() is null) return Unauthorized();
        await pushes.MarkAskedAsync(Actor, HttpContext.RequestAborted);
        return NoContent();
    }

    /// <summary>"Nhận thông báo đẩy" for the signed-in account (every device, every company).</summary>
    [HttpPost]
    public async Task<IActionResult> AccountPush(bool enabled)
    {
        if (await Current() is null) return Unauthorized();
        await pushes.SetAccountEnabledAsync(Actor, enabled, HttpContext.RequestAborted);
        return NoContent();
    }

    [HttpPost]
    public async Task<IActionResult> Subscribe(string? endpoint, string? p256dh, string? auth)
    {
        if (await Current() is not { } m) return Unauthorized();
        var s = new CustomerPushSubscription(endpoint ?? "", p256dh ?? "", auth ?? "");
        if (!CustomerPushCrypto.Valid(s)) return BadRequest();
        await pushes.SubscribeAsync(m.CustomerId, Actor, s, Request.Headers.UserAgent.ToString(), HttpContext.RequestAborted);
        return NoContent();
    }

    [HttpPost]
    public async Task<IActionResult> Unsubscribe(string? endpoint)
    {
        if (await Current() is not { } m) return Unauthorized();
        if (!string.IsNullOrWhiteSpace(endpoint)) await pushes.UnsubscribeAsync(m.CustomerId, Actor, endpoint, HttpContext.RequestAborted);
        return NoContent();
    }

    /// <summary>A test notification to the signed-in user's own devices in this company.</summary>
    [HttpPost]
    public async Task<IActionResult> TestPush()
    {
        if (await Current() is not { } m) return Unauthorized();
        var sent = await sender.SendAsync(m.CustomerId, new("Hóa đơn tự động", $"Thông báo thử cho {m.Name}: thiết bị này sẽ nhận tin khi có tiền về.", "/", "test"), Actor, HttpContext.RequestAborted);
        return Json(new { sent });
    }
}
