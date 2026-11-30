using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using TAPortal.Web.Models;
using TAPortal.Web.Services.TaxInvoices;

namespace TAPortal.Web.Controllers;

// Hóa đơn cổng thuế (TAX-INVOICE-DOWNLOAD, migration 078): customers with a hoadondientu.gdt.gov.vn account and what was
// downloaded for each. The download itself happens in each customer's workspace (tab "Hóa đơn cổng thuế").
[Authorize(Policy = AdminPermissions.Policy.TaxInvoicesView)]
public sealed class TaxInvoicesController(ITaxInvoiceStore store, ILogger<TaxInvoicesController> logger) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "Hóa đơn cổng thuế";
        try { return View(new TaxInvoiceOverviewVm(await store.OverviewAsync(), true)); }
        catch (SqlException ex)
        {
            logger.LogWarning(ex, "Tax invoice overview unavailable.");
            return View(new TaxInvoiceOverviewVm([], false));
        }
    }
}
