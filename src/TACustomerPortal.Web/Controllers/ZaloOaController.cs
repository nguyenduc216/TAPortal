using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using TAPortal.Integrations;
using TAPortal.Integrations.Notifications;
using TAPortal.Integrations.ZaloMiniApp;

namespace TACustomerPortal.Web.Controllers;

/// <summary>What the "Zalo OA" page shows: the OA link and whether the signed-in user's phone follows it (shared from Zalo).</summary>
public sealed record ZaloOaPage(string? OaId, string? Link, string? Phone, bool Linked);

/// <summary>
/// "Zalo OA" of Hóa đơn tự động (operator 2026-12-01): the QR of the OA that sends order QR pictures in the Zalo chat, to copy
/// and send to the company's customers, and whether the signed-in user follows it. Following + sharing the phone is the
/// first step of the overview's first setup.
/// </summary>
[Route("zalo-oa"), ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class ZaloOaController(NotificationSettings settings, IZaloOaChatStore chats, ZaloAccountService accounts, ILogger<ZaloOaController> logger) : Controller
{
    public static string OaLink(string oaId) => $"https://zalo.me/{oaId}";

    [HttpGet("")]
    public async Task<IActionResult> Index() => View(await PageAsync(this, settings, chats, accounts, logger, HttpContext.RequestAborted));

    /// <summary>The OA's QR as a PNG (scanned with Zalo it opens the OA), for "Sao chép ảnh QR" / "Tải ảnh QR".</summary>
    [HttpGet("qr.png")]
    public async Task<IActionResult> Qr()
    {
        if (await settings.SystemOaIdAsync(HttpContext.RequestAborted) is not string oaId) return NotFound();
        return File(QrImage.Png(OaLink(oaId), 14), "image/png", "zalo-oa-qr.png");
    }

    /// <summary>The page model, also read by the overview (first setup step). A part that cannot be read counts as not linked.</summary>
    public static async Task<ZaloOaPage> PageAsync(Controller c, NotificationSettings settings, IZaloOaChatStore chats, ZaloAccountService accounts, ILogger logger, CancellationToken ct)
    {
        string? oaId = null, phone = null;
        var linked = false;
        try
        {
            oaId = await settings.SystemOaIdAsync(ct);
            if (oaId is not null && Guid.TryParse(c.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            {
                phone = (await accounts.PanelAsync(userId, ct))?.Phone;
                linked = phone is not null && await chats.PhoneLinkedAsync(phone, ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Zalo OA page: the follow state could not be read.");
        }
        return new(oaId, oaId is null ? null : OaLink(oaId), phone, linked);
    }
}
