using Microsoft.AspNetCore.Mvc;
using TACustomerPortal.Web.Models;
using TACustomerPortal.Web.Services;
using TAPortal.Integrations;
using TAPortal.Integrations.Branding;

namespace TACustomerPortal.Web.Controllers;

// "In standee" of a receiving account (operator 2026-11-30): banner, logo as avatar, company name / address / hotline,
// colours, the account's static QR and details, "Thiết kế bởi hệ thống hoadontudong.vn". Every member can view and print;
// owners and admins change it.
public sealed partial class BanksController
{
    [HttpGet]
    public async Task<IActionResult> Standee(Guid id, [FromServices] IStandeeStore standees, [FromServices] ILogoStore logos)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (await store.BankAccountAsync(m.CustomerId, id) is not { } account) return NotFound();
        return View(await StandeeVm(m, account, standees, logos));
    }

    [HttpPost]
    public async Task<IActionResult> Standee(Guid id, StandeeInput input, IFormFile? banner, bool removeBanner, [FromServices] IStandeeStore standees, [FromServices] ILogoStore logos)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        if (await store.BankAccountAsync(m.CustomerId, id) is not { } account) return NotFound();
        var (image, error) = await Services.StandeeBanner.ReadAsync(banner, clock.GetUtcNow().UtcDateTime, HttpContext.RequestAborted);
        if (!ModelState.IsValid || error is not null)
        {
            if (error is not null) ModelState.AddModelError("banner", error);
            Response.StatusCode = StatusCodes.Status400BadRequest;
            var vm = await StandeeVm(m, account, standees, logos);
            return View(vm with { Standee = Posted(vm.Standee, input) });
        }
        await standees.SaveAsync(m.CustomerId, Posted(BankStandee.Default(id), input), Actor);
        if (image is not null) await standees.SaveBannerAsync(m.CustomerId, id, image, Actor);
        else if (removeBanner) await standees.RemoveBannerAsync(m.CustomerId, id, Actor);
        Flash("Đã lưu mẫu standee.");
        return RedirectToAction(nameof(Standee), new { id });
    }

    [HttpGet]
    public async Task<IActionResult> StandeeBanner(Guid id, [FromServices] IStandeeStore standees)
    {
        if (await Current() is not { } m) return SelectCustomer();
        return await standees.BannerAsync(m.CustomerId, id) is { } image ? PayController.LogoFile(this, image) : NotFound();
    }

    private static BankStandee Posted(BankStandee current, StandeeInput input)
    {
        static string? Text(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
        return current with
        {
            DisplayName = Text(input.DisplayName), Address = Text(input.Address), Hotline = Text(input.Hotline), Tagline = Text(input.Tagline),
            AccentColor = BankStandee.Color(input.AccentColor, BankStandee.DefaultAccent),
            BackgroundColor = BankStandee.Color(input.BackgroundColor, BankStandee.DefaultBackground)
        };
    }

    private async Task<StandeeVm> StandeeVm(CustomerMembership m, BankAccount account, IStandeeStore standees, ILogoStore logos)
    {
        var standee = await standees.GetAsync(m.CustomerId, account.Id) ?? BankStandee.Default(account.Id);
        var logo = await logos.LogoVersionAsync(m.CustomerId, null) is DateTime at ? LogoImage.Version(at) : null;
        // Only an active account with a notified receiving number gets a QR: money sent elsewhere would never be seen.
        var qr = account.IsActive && account.ReceiveAccount is string receive ? QrImage.Svg(VietQr.Static(account.BankBin, receive), 10) : null;
        return new StandeeVm(m, CanManage(m), account, standee, logo, qr);
    }
}
