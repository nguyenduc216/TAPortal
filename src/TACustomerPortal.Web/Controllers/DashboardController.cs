using Microsoft.AspNetCore.Mvc;
using TACustomerPortal.Web.Models;
using TACustomerPortal.Web.Security;
using TACustomerPortal.Web.Services;
using TAPortal.Integrations.Branding;
using TAPortal.Integrations.Tingee;

namespace TACustomerPortal.Web.Controllers;
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class DashboardController(ICurrentCustomerContext customer, IPaymentStore payments, ILogoStore logos, IOrderInvoiceStore invoices,
    ILogger<DashboardController> logger, IServiceProvider services) : Controller
{
    /// <summary>Operator 2026-12-15: <paramref name="from"/> / <paramref name="to"/> (yyyy-MM-dd) choose the days of the business figures.</summary>
    public async Task<IActionResult> Index(string? from = null, string? to = null)
    {
        var current = await customer.Get();
        if (current is null) return RedirectToAction("SelectCustomer", "Account");
        // The first-setup timeline is for the people who can do the steps (OWNER / ADMIN).
        if (CustomerAreaController.CanManage(current))
        {
            ViewData["Setup"] = await SetupAsync(current);
            var range = DashboardRange.Parse(from, to, DateTime.UtcNow);
            ViewData["Stats"] = await StatsAsync(current, range);
            ViewData["StatsRangePicked"] = from is not null || to is not null;
        }
        return View(current);
    }

    /// <summary>Operator 2026-12-03: the business figures for OWNER / ADMIN; the overview still opens when they cannot be read.</summary>
    private async Task<DashboardStats?> StatsAsync(CustomerMembership m, DashboardRange range)
    {
        if (services.GetService<IDashboardStatsStore>() is not { } stats
            || !Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var userId)) return null;
        try { return await stats.ReadAsync(m.CustomerId, userId, m.Role == "OWNER", DateTime.UtcNow, range, HttpContext.RequestAborted); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Dashboard figures could not be read.");
            return null;
        }
    }

    /// <summary>Where the company stands in its first setup; a part that cannot be read counts as not done yet.</summary>
    private async Task<SetupProgress> SetupAsync(CustomerMembership m)
    {
        async Task<T> Try<T>(Func<Task<T>> read, T fallback)
        {
            try { return await read(); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Setup progress: one part could not be read.");
                return fallback;
            }
        }
        var hasLogo = await Try(async () => await logos.LogoVersionAsync(m.CustomerId, null) is not null, false);
        var hasBank = await Try(async () => (await payments.BankAccountsAsync(m.CustomerId)).Any(b => b.IsActive && b.ReceiveAccount is not null), false);
        var invoice = await Try(async () => (CustomerInvoiceSettings?)await invoices.SettingsAsync(m.CustomerId, HttpContext.RequestAborted), null);
        var hasOrder = await Try(async () => (await payments.OrdersAsync(m.CustomerId)).Count > 0, false);
        // A temporary password is changed before any page opens (MustChangePasswordGate): reaching the overview means done.
        var ownPassword = !User.HasClaim(CustomerIdentity.MustChangePasswordClaim, "1");
        // Step 1 (operator 2026-12-01): the signed-in user follows Hóa đơn tự động's Zalo OA and shared the phone; left out
        // while no OA is set up.
        bool? zalo = null;
        if (services.GetService<TAPortal.Integrations.Notifications.NotificationSettings>() is { } settings
            && services.GetService<TAPortal.Integrations.Notifications.IZaloOaChatStore>() is { } chats
            && services.GetService<TAPortal.Integrations.ZaloMiniApp.ZaloAccountService>() is { } accounts)
        {
            var page = await ZaloOaController.PageAsync(this, settings, chats, accounts, logger, HttpContext.RequestAborted);
            if (page.OaId is not null) zalo = page.Linked;
            ViewData["ZaloOa"] = page;   // the step-1 popup (QR, link, the account's phone)
        }
        // Step 1 (operator 2026-12-14): the three legal confirmations, one check each.
        IReadOnlyList<SetupCheck>? legal = null;
        if (services.GetService<SellerConsents>() is { } consents)
        {
            var confirmed = await Try(async () => (await consents.CurrentAsync(m.CustomerId, HttpContext.RequestAborted)).Select(c => c.Kind).ToHashSet(),
                new HashSet<string>());
            legal = SellerConsentDocs.All.Select(d => new SetupCheck(d.Title, confirmed.Contains(d.Kind))).ToList();
        }
        return SetupProgress.Build(!string.IsNullOrWhiteSpace(m.Name), !string.IsNullOrWhiteSpace(m.TaxCode), hasLogo, ownPassword, hasBank,
            invoice?.IsConnected == true, invoice?.HasTemplate == true, hasOrder, zalo, legal);
    }
}
