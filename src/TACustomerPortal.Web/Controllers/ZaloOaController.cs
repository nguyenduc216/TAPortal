using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using TAPortal.Integrations;
using TAPortal.Integrations.Notifications;
using TAPortal.Integrations.ZaloMiniApp;

namespace TACustomerPortal.Web.Controllers;

/// <summary>What the "Zalo OA" page shows: the OA link and whether the signed-in user's phone follows it (shared from Zalo).</summary>
public sealed record ZaloOaPage(string? OaId, string? Link, string? Phone, bool Linked);

/// <summary>
/// Zalo OA helpers of Hóa đơn tự động (operator 2026-12-01): the QR picture of an OA, and whether the signed-in user follows
/// Hóa đơn tự động's OA (step 1 of the overview's first setup). Shown in the "Zalo" section of "Cài đặt thông báo".
/// </summary>
[Route("zalo-oa"), ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class ZaloOaController : Controller
{
    public static string OaLink(string oaId) => $"https://zalo.me/{oaId}";

    /// <summary>Operator 2026-12-01: Zalo lives in a section of "Cài đặt thông báo", not on a page of its own.</summary>
    [HttpGet("")]
    public IActionResult Index() => Redirect(Url.Action("Index", "Notifications") + "#zalo");

    /// <summary>
    /// The QR of a Zalo OA (scanned with Zalo it opens the OA) as a PNG, for "Sao chép ảnh QR" / "Tải ảnh QR": the OA id is a
    /// public number (https://zalo.me/&lt;id&gt;), so any id is drawn; nothing is read from the company.
    /// </summary>
    [HttpGet("qr.png")]
    public IActionResult Qr(string? oa) =>
        oa is { Length: >= 5 and <= 30 } && oa.All(char.IsAsciiDigit) ? File(QrImage.Png(OaLink(oa), 14), "image/png", "zalo-oa-qr.png") : NotFound();

    /// <summary>
    /// Operator 2026-12-02: a link code for the signed-in user's phone, sent to the OA to link it in one message (see ZaloOaChat).
    /// 400 without a phone on the account, 429 after too many codes in an hour.
    /// </summary>
    [HttpPost("code")]
    public async Task<IActionResult> Code([FromServices] IZaloOaChatStore chats, [FromServices] ZaloAccountService accounts)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Forbid();
        if (NotificationCatalog.ZaloPhone((await accounts.PanelAsync(userId, HttpContext.RequestAborted))?.Phone) is not string phone)
            return BadRequest(new { error = "Tài khoản chưa có số điện thoại." });
        var code = await ZaloOaChat.IssueLinkCodeAsync(chats, TemporaryPasswordZns.LocalPhone(phone), DateTime.UtcNow, HttpContext.RequestAborted);
        return code is null ? StatusCode(429, new { error = "Bạn đã lấy quá nhiều mã. Vui lòng thử lại sau 1 giờ." })
            : Json(new { code, minutes = (int)ZaloOaChatText.LinkCodeLifetime.TotalMinutes });
    }

    /// <summary>Whether the signed-in user's phone is linked to the OA now (the popup asks every few seconds).</summary>
    [HttpGet("state")]
    public async Task<IActionResult> State([FromServices] IZaloOaChatStore chats, [FromServices] ZaloAccountService accounts)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Forbid();
        var phone = (await accounts.PanelAsync(userId, HttpContext.RequestAborted))?.Phone;
        return Json(new { linked = phone is not null && await chats.PhoneLinkedAsync(phone, HttpContext.RequestAborted) });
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
