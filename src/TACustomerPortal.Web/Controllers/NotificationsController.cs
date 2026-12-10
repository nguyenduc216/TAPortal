using Microsoft.AspNetCore.Mvc;
using TACustomerPortal.Web.Security;
using TACustomerPortal.Web.Services;
using TAPortal.Integrations.Notifications;

namespace TACustomerPortal.Web.Controllers;

public sealed record NotificationsVm(CustomerMembership Customer, NotificationRecipients Recipients, IReadOnlyList<ChannelView> Channels,
    IReadOnlyList<OutboxEntry> Recent, IReadOnlyList<string> Errors, string? ErrorChannel, ZaloTemplateCheck? Check = null, ZaloSection? Zalo = null);

/// <summary>
/// The "Zalo" section of the settings page (operator 2026-12-01): <paramref name="CompanyOaId"/> is the OA the company's buyers
/// follow (its own OA from its Zalo OA channel, or Hóa đơn tự động's OA when <paramref name="SharedOa"/>); <paramref name="System"/>
/// is the signed-in user's link with Hóa đơn tự động's OA. <paramref name="ZnsOnly"/>: "Chỉ gửi qua ZNS" (operator 2026-12-10, default on).
/// </summary>
public sealed record ZaloSection(string? CompanyOaId, bool SharedOa, ZaloOaPage System, bool ZnsOnly = true);

// "Cài đặt thông báo" (operator decision 2026-11-05), OWNER/ADMIN only:
// 1. Nhận thông báo từ T.A: where T.A's system channels reach this company (email, Zalo phone, Telegram chat id).
// 2. The company's own channels (Zalo OA, Telegram group, SMTP) used to notify its buyers and its staff group.
// Everything is read and written for the signed-in company only (scope CUSTOMER + its id); secrets are never shown back.
public sealed class NotificationsController(ICurrentCustomerContext customer, NotificationSettings settings) : CustomerAreaController(customer)
{
    public async Task<IActionResult> Index()
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        return View(await Model(m, [], null));
    }

    // Step-by-step guide to connect the company's own Zalo OA (operator 2026-11-25): each company sends ZNS to its buyers
    // from its own OA; the guide sits next to the Zalo OA card. Same access as the settings page.
    public async Task<IActionResult> ZaloGuide()
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        return View();
    }

    // Standard ZNS templates (operator 2026-12-01): ready-to-copy templates for the company's own Zalo OA whose parameter
    // names match the data Hóa đơn tự động sends. Same access as the settings page.
    public async Task<IActionResult> ZaloTemplates()
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        return View(ZnsStandardTemplates.All);
    }

    [HttpPost]
    public async Task<IActionResult> Recipients(string? email, string? zaloPhone, string? telegramChatId, string[]? events)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        var errors = await settings.SaveRecipientsAsync(m.CustomerId, email, zaloPhone, telegramChatId, events ?? [], Actor, HttpContext.RequestAborted);
        if (errors.Count > 0) { Response.StatusCode = StatusCodes.Status400BadRequest; return View(nameof(Index), await Model(m, errors, "RECIPIENTS")); }
        Flash("Đã lưu nơi nhận thông báo từ Hóa đơn tự động.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Save(string channel, bool enabled, string[]? events, string[]? clear)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        var form = NotificationCatalog.Fields(channel).ToDictionary(f => f.Key, f => (string?)Request.Form["f_" + f.Key].ToString());
        var errors = await settings.SaveAsync(NotificationScope.Customer, m.CustomerId, channel, enabled, events ?? [], form, clear ?? [], Actor, HttpContext.RequestAborted);
        if (errors.Count > 0) { Response.StatusCode = StatusCodes.Status400BadRequest; return View(nameof(Index), await Model(m, errors, channel)); }
        Flash($"Đã lưu kênh {NotificationCatalog.Label(channel)}.");
        return RedirectToAction(nameof(Index));
    }

    // "Chỉ gửi qua ZNS" (operator 2026-12-10, default on): messages to the company's buyers go by ZNS, skipping the OA chat
    // (used only when the ZNS cannot be sent); off: the free chat first for buyers who interacted with the OA in 7 days.
    [HttpPost]
    public async Task<IActionResult> ZnsOnly(bool znsOnly)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        if (HttpContext.RequestServices.GetService<IZaloOaChatStore>() is not { } chats) return NotFound();
        await chats.SetZnsOnlyAsync(m.CustomerId, znsOnly, HttpContext.RequestAborted);
        Flash(znsOnly ? "Đã bật Chỉ gửi qua ZNS: tin gửi khách hàng đi bằng ZNS, chỉ dùng tin nhắn Zalo OA khi ZNS không gửi được."
            : "Đã tắt Chỉ gửi qua ZNS: khách đã nhắn tin với Zalo OA trong 7 ngày nhận tin nhắn OA (miễn phí), khách khác nhận ZNS.");
        return RedirectToAction(nameof(Index));
    }

    // "Kiểm tra mẫu với Zalo" (operator 2026-12-01): reads the template typed in the Zalo OA card from Zalo and shows how its
    // parameters map onto the payment data; the company applies the mapping and saves the channel itself.
    [HttpPost]
    public async Task<IActionResult> CheckTemplate()
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        var check = await settings.CheckZaloTemplateAsync(m.CustomerId, Request.HasFormContentType ? Request.Form["f_templateId"].ToString() : null, HttpContext.RequestAborted);
        return View(nameof(Index), await Model(m, [], null) with { Check = check });
    }

    [HttpPost]
    public async Task<IActionResult> Test(string channel, string? recipient)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        if (!NotificationCatalog.Allowed(NotificationScope.Customer, channel)) return BadRequest();
        var result = await settings.TestAsync(NotificationScope.Customer, m.CustomerId, channel, recipient, HttpContext.RequestAborted);
        Flash(result, error: !result.StartsWith("Gửi thử thành công", StringComparison.Ordinal));
        return RedirectToAction(nameof(Index));
    }

    private async Task<NotificationsVm> Model(CustomerMembership m, IReadOnlyList<string> errors, string? errorChannel)
    {
        var ct = HttpContext.RequestAborted;
        var channels = await settings.ChannelsAsync(NotificationScope.Customer, m.CustomerId, ct);
        return new(m, await settings.RecipientsAsync(m.CustomerId, ct), channels, await settings.RecentAsync(NotificationScope.Customer, m.CustomerId, 30, ct),
            errors, errorChannel, Zalo: await ZaloAsync(m.CustomerId, channels, ct));
    }

    private async Task<ZaloSection?> ZaloAsync(Guid customerId, IReadOnlyList<ChannelView> channels, CancellationToken ct)
    {
        var services = HttpContext.RequestServices;
        if (services.GetService<IZaloOaChatStore>() is not { } chats || services.GetService<TAPortal.Integrations.ZaloMiniApp.ZaloAccountService>() is not { } accounts) return null;
        var system = await ZaloOaController.PageAsync(this, settings, chats, accounts, services.GetRequiredService<ILogger<NotificationsController>>(), ct);
        var zalo = channels.FirstOrDefault(c => c.Channel == NotificationChannelKind.ZaloOa);
        var shared = zalo?.SharedOa == true;
        var own = zalo?.Settings.GetValueOrDefault("oaId") is { } id && System.Text.RegularExpressions.Regex.IsMatch(id, "^[0-9]{5,30}$") ? id : null;
        return new(shared ? system.OaId : own, shared, system, await ZnsOnlyAsync(chats, customerId, ct));
    }

    private async Task<bool> ZnsOnlyAsync(IZaloOaChatStore chats, Guid customerId, CancellationToken ct)
    {
        try
        {
            return await chats.ZnsOnlyAsync(customerId, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            HttpContext.RequestServices.GetRequiredService<ILogger<NotificationsController>>().LogWarning(ex, "Settings page: the ZNS-only setting could not be read.");
            return true;   // the default
        }
    }
}
