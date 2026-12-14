using Microsoft.AspNetCore.Mvc;
using TACustomerPortal.Web.Models;
using TACustomerPortal.Web.Security;
using TACustomerPortal.Web.Services;

namespace TACustomerPortal.Web.Controllers;

/// <summary>
/// "Xác nhận pháp lý" (SELLER-CONSENT-OTP, operator 2026-12-14): the documents the company agrees to, each confirmed with a
/// Zalo OTP sent to the signed-in owner's or admin's own phone; the page shows who confirmed which version and when.
/// One code confirms every document ticked. Other members only see the state.
/// </summary>
[Route("consents")]
public sealed class ConsentsController(ICurrentCustomerContext customer, SellerConsents consents) : CustomerAreaController(customer)
{
    public const string ChallengeKey = "ConsentChallenge", KindsKey = "ConsentKinds";

    /// <param name="need">The step that sent the user here (<see cref="SellerConsentKinds"/>): its missing documents are ticked.</param>
    [HttpGet("")]
    public async Task<IActionResult> Index(string? need = null, string? returnUrl = null)
    {
        if (await Current() is not { } m) return SelectCustomer();
        var current = await consents.CurrentAsync(m.CustomerId, HttpContext.RequestAborted);
        var pending = TempData[KindsKey]?.ToString()?.Split(',', StringSplitOptions.RemoveEmptyEntries)
            ?? (need is null ? [] : (await consents.MissingAsync(m.CustomerId, need, HttpContext.RequestAborted)).Select(d => d.Kind).ToArray());
        return View(new ConsentsVm(m, CanManage(m), current, pending, TempData[ChallengeKey]?.ToString(), Local(returnUrl)));
    }

    [HttpPost("send")]
    public async Task<IActionResult> Send([FromForm] string[]? kinds, string? returnUrl)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        var picked = (kinds ?? []).Where(k => SellerConsentDocs.Get(k) is not null).Distinct().ToArray();
        if (picked.Length == 0)
        {
            Flash("Đánh dấu \"Tôi đã đọc và đồng ý\" ở văn bản cần xác nhận rồi bấm gửi mã.", error: true);
            return RedirectToAction(nameof(Index), new { returnUrl = Local(returnUrl) });
        }
        var r = await consents.SendAsync(Actor, Ip, HttpContext.RequestAborted);
        TempData[KindsKey] = string.Join(',', picked);
        if (r.Ok)
        {
            TempData[ChallengeKey] = r.ChallengeId!.Value.ToString();
            Flash($"Đã gửi mã xác nhận qua Zalo tới số {r.MaskedPhone}. Mã có hiệu lực 5 phút.");
        }
        else Flash(r.Error ?? "Chưa gửi được mã xác nhận.", error: true);
        return RedirectToAction(nameof(Index), new { returnUrl = Local(returnUrl) });
    }

    [HttpPost("confirm")]
    public async Task<IActionResult> Confirm(Guid challengeId, string? code, string? kinds, string? returnUrl)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        var picked = (kinds ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
        var error = await consents.ConfirmAsync(m.CustomerId, Actor, picked, challengeId, code, Ip, Request.Headers.UserAgent.ToString(), HttpContext.RequestAborted,
            m.Name, m.TaxCode);
        if (error is not null)
        {
            Flash(error, error: true);
            TempData[KindsKey] = kinds;
            if (!error.Contains("gửi lại", StringComparison.Ordinal)) TempData[ChallengeKey] = challengeId.ToString();   // keep the code form open for another try
            return RedirectToAction(nameof(Index), new { returnUrl = Local(returnUrl) });
        }
        Flash("Đã xác nhận bằng mã OTP Zalo. Thời điểm xác nhận được lưu lại.");
        return Local(returnUrl) is string back ? LocalRedirect(back) : RedirectToAction(nameof(Index));
    }

    private string? Ip => HttpContext.Connection.RemoteIpAddress?.ToString();

    private string? Local(string? url) => url is { Length: > 0 } && Url.IsLocalUrl(url) ? url : null;
}
