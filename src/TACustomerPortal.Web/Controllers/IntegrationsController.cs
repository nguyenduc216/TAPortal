using Microsoft.AspNetCore.Mvc;
using TACustomerPortal.Web.Models;
using TACustomerPortal.Web.Security;
using TACustomerPortal.Web.Services;
using TAPortal.Integrations.Billing;
using TAPortal.Integrations.Notifications;

namespace TACustomerPortal.Web.Controllers;

// SERVICE-PACKAGES phase 6 (operator 2026-12-03): "Tích hợp" - the workspace's webhook (plans with webhook) and API keys
// (plans with API). Owner of the account only (spec: webhook/API belong to the account owner). The signing secret and a new
// API key are shown once.
public sealed class IntegrationsController(ICurrentCustomerContext customer, ICustomerWebhookStore webhooks, IApiKeyStore keys) : CustomerAreaController(customer)
{
    public async Task<IActionResult> Index()
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (m.Role != "OWNER") return Forbid();
        var hasWebhook = await webhooks.HasFeatureAsync(m.CustomerId);
        var hasApi = await keys.HasFeatureAsync(m.CustomerId);
        return View(new IntegrationsVm(m, hasWebhook, await webhooks.GetAsync(m.CustomerId), hasWebhook ? await webhooks.DeliveriesAsync(m.CustomerId) : [],
            hasApi, hasApi ? await keys.KeysAsync(m.CustomerId) : [], TempData["IntegrationSecret"] as string, TempData["IntegrationKey"] as string,
            $"{Request.Scheme}://{Request.Host}/api/v1/orders"));
    }

    [HttpPost]
    public async Task<IActionResult> SaveWebhook(string? url, bool enabled, bool newSecret)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (m.Role != "OWNER") return Forbid();
        if (!await webhooks.HasFeatureAsync(m.CustomerId)) { Flash("Gói hiện tại không có webhook. Nâng lên gói Tiêu chuẩn hoặc Doanh nghiệp.", error: true); return RedirectToAction(nameof(Index)); }
        if (!CustomerWebhookRules.IsValidUrl(url) || !await PublicHostGuard.IsPublicAsync(new Uri(url!.Trim()).Host, HttpContext.RequestAborted))
        {
            Flash("Địa chỉ webhook phải là https://… của một máy chủ công khai.", error: true);
            return RedirectToAction(nameof(Index));
        }
        var secret = await webhooks.SaveAsync(m.CustomerId, url, enabled, newSecret, Actor, HttpContext.RequestAborted);
        if (secret is not null) TempData["IntegrationSecret"] = secret;
        Flash(secret is null ? "Đã lưu webhook." : "Đã lưu webhook. Khóa ký (signing secret) hiện bên dưới một lần duy nhất, hãy lưu lại.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> CreateKey(string? name)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (m.Role != "OWNER") return Forbid();
        if (!await keys.HasFeatureAsync(m.CustomerId)) { Flash("Gói hiện tại không có API. Nâng lên gói Doanh nghiệp.", error: true); return RedirectToAction(nameof(Index)); }
        name = string.IsNullOrWhiteSpace(name) ? "Khóa API" : name.Trim()[..Math.Min(100, name.Trim().Length)];
        var (_, key) = await keys.CreateAsync(m.CustomerId, name, Actor);
        TempData["IntegrationKey"] = key;
        Flash("Đã tạo khóa API. Khóa hiện bên dưới một lần duy nhất, hãy lưu lại.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> RevokeKey(Guid id)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (m.Role != "OWNER") return Forbid();
        Flash(await keys.RevokeAsync(m.CustomerId, id, Actor) ? "Đã thu hồi khóa API." : "Khóa không tồn tại hoặc đã thu hồi.");
        return RedirectToAction(nameof(Index));
    }
}
