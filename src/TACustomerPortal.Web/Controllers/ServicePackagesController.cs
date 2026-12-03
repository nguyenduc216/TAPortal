using Microsoft.AspNetCore.Mvc;
using TACustomerPortal.Web.Models;
using TACustomerPortal.Web.Security;
using TAPortal.Shared;

namespace TACustomerPortal.Web.Controllers;

// "Gói dịch vụ": the company's available transactions and invoices, the packages T.A sells, and the company's purchases.
// Buying creates a PENDING purchase; T.A confirms the payment (automatic payment comes later) and the quantities are
// added. Every query is scoped to the company selected at sign-in; buying and cancelling need OWNER or ADMIN.
public sealed class ServicePackagesController(ICurrentCustomerContext customer, IServicePackageStore store, TimeProvider clock, IServiceUsageStore? usage = null,
    IServiceBillingStore? billing = null) : CustomerAreaController(customer)
{
    public async Task<IActionResult> Index()
    {
        if (await Current() is not { } m) return SelectCustomer();
        try { ViewData["Unlimited"] = await store.IsUnlimitedAsync(m.CustomerId); } catch (Exception ex) when (ex is not OperationCanceledException) { ViewData["Unlimited"] = false; }
        // SERVICE-PACKAGES phase 2: the usage ledger (empty before migration 093 or when it cannot be read).
        IReadOnlyList<ServiceUsageEntry> entries = [];
        IReadOnlyList<ServiceUsageMonth> months = [];
        IReadOnlyList<ServiceOverageBill> bills = [];
        if (billing is not null)
        {
            try { bills = await billing.BillsAsync(m.CustomerId, null, 24); } catch (Exception ex) when (ex is not OperationCanceledException) { bills = []; }
        }
        if (usage is not null)
        {
            try { entries = await usage.EntriesAsync(m.CustomerId, 50); months = await usage.MonthsAsync(m.CustomerId, 6); }
            catch (Exception ex) when (ex is not OperationCanceledException) { entries = []; months = []; }
        }
        return View(new ServicePackagesPageVm(m, m.Role == "OWNER", await store.BalanceAsync(m.CustomerId), await store.PackagesAsync(activeOnly: true),
            await store.PurchasesAsync(m.CustomerId, null, 100), clock.GetUtcNow().UtcDateTime, entries, months, bills));
    }

    [HttpPost]
    public async Task<IActionResult> Buy(Guid packageId)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (m.Role != "OWNER") return Forbid();   // phase 5: only the account owner buys
        var (outcome, purchase) = await store.RequestAsync(m.CustomerId, packageId, ServicePurchaseVia.Customer, Actor);
        if (outcome == ServicePurchaseOutcome.Done && purchase is not null)
            Flash($"Đã tạo yêu cầu mua {purchase.PackageName} (mã {purchase.PurchaseNo}, {ServicePackageRules.Money(purchase.Amount)}). Số lượng sẽ được cộng ngay khi Hóa đơn tự động xác nhận đã nhận thanh toán.");
        else
            Flash(outcome == ServicePurchaseOutcome.AuditUnavailable ? "Chưa tạo được yêu cầu mua gói, vui lòng thử lại sau." : "Gói này không còn mở bán. Vui lòng chọn gói khác.", error: true);
        return RedirectToAction(nameof(Index));
    }

    /// <summary>SERVICE-PACKAGES phase 3: releases the payments held while the sync was stopped, (a) without or (b) with automatic invoices.</summary>
    [HttpPost]
    public async Task<IActionResult> Resync(bool autoInvoice, [FromServices] TAPortal.Integrations.Billing.IServiceSyncStore sync)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        var state = await sync.StateAsync(m.CustomerId);
        if (state.Blocked)
        {
            Flash("Đồng bộ vẫn đang tạm dừng. Vui lòng mua gói hoặc thanh toán phiếu thu trước.", error: true);
            return RedirectToAction(nameof(Index));
        }
        var n = await sync.ReleaseAsync(m.CustomerId, autoInvoice);
        Flash(n == 0 ? "Không còn giao dịch nào chờ đồng bộ."
            : autoInvoice ? $"Đang đồng bộ {n} giao dịch; đơn hàng đã thanh toán đủ được xuất hóa đơn tự động như thường lệ."
            : $"Đang đồng bộ {n} giao dịch; hóa đơn của các đơn này bạn xuất tay trên từng đơn hàng.");
        return Redirect(Request.Headers.Referer.FirstOrDefault() is { } back && Url.IsLocalUrl(new Uri(back).PathAndQuery) ? new Uri(back).PathAndQuery : Url.Action(nameof(Index))!);
    }

    [HttpPost]
    public async Task<IActionResult> Cancel(Guid id)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (m.Role != "OWNER") return Forbid();
        var outcome = await store.CancelAsync(id, m.CustomerId, "Khách hàng hủy yêu cầu", Actor);
        if (outcome == ServicePurchaseOutcome.NotFound) return NotFound();
        Flash(outcome switch
        {
            ServicePurchaseOutcome.Done => "Đã hủy yêu cầu mua gói.",
            ServicePurchaseOutcome.NotPending => "Yêu cầu này đã được xử lý nên không thể hủy.",
            _ => "Chưa hủy được yêu cầu, vui lòng thử lại sau."
        }, error: outcome != ServicePurchaseOutcome.Done);
        return RedirectToAction(nameof(Index));
    }
}
