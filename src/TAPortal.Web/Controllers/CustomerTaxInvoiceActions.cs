using System.IO.Compression;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using TAPortal.Web.Models;
using TAPortal.Web.Services;
using TAPortal.Web.Services.TaxInvoices;

namespace TAPortal.Web.Controllers;

// Customer Workspace → "Hóa đơn cổng thuế" (TAX-INVOICE-DOWNLOAD): log in to hoadondientu.gdt.gov.vn with the
// customer's EINVOICE_PORTAL account (Tài khoản hệ thống), the staff member typing the CAPTCHA shown from GDT; then list
// the sold (bán ra) and purchase (mua vào) invoices of a period, store them per customer, fetch their XML and flag
// those that need a look (cancelled, replaced, adjusted, refused, other buyer tax code).
public sealed partial class CustomersController
{
    private const string TaxInvoiceStoreUnavailable = "Không đọc/ghi được bảng hóa đơn cổng thuế (dbo.CustomerTaxInvoices). Kiểm tra migration 078 và quyền cơ sở dữ liệu.";

    [HttpGet]
    [Authorize(Policy = AdminPermissions.Policy.TaxInvoicesView)]
    public async Task<IActionResult> TaxInvoices(Guid id, string? direction, DateOnly? from, DateOnly? to, bool problems, [FromServices] ITaxInvoiceStore store,
        [FromServices] TaxInvoiceSync sync, [FromServices] ICustomerSecretProtector secrets)
    {
        var customer = await customers.GetAsync(id);
        if (customer is null) return NotFound();
        var (f, t) = Period(from, to);
        var filter = new TaxInvoiceFilter(direction is TaxInvoiceDirections.Sold or TaxInvoiceDirections.Purchase ? direction : null, f, t, problems);
        ViewData["Workspace"] = CustomerWorkspaceHeader.From(customer, CustomerWorkspace.TaxInvoices);
        var canSync = AdminPermissions.Has(User, AdminPermissions.TaxInvoicesSync);
        var expires = ActorOrNull() is Guid actor ? sync.SessionExpiresAt(actor, id) : null;
        try
        {
            var account = await store.GetPortalAccountAsync(id);
            var rows = await store.ListAsync(id, filter, CustomerTaxInvoicesVm.MaxRows + 1);
            var syncs = await store.RecentSyncsAsync(id, 8);
            return View(new CustomerTaxInvoicesVm(customer, account, rows.Take(CustomerTaxInvoicesVm.MaxRows).ToList(), syncs, filter, expires, canSync, true, secrets.Enabled,
                rows.Count > CustomerTaxInvoicesVm.MaxRows));
        }
        catch (SqlException ex)
        {
            logger.LogWarning(ex, "Tax invoices unavailable for customer {CustomerId}.", id);
            return View(new CustomerTaxInvoicesVm(customer, null, [], [], filter, expires, canSync, false, secrets.Enabled, false));
        }
    }

    // Called by ta-taxinvoice.js: a fresh CAPTCHA from GDT, as JSON { key, image } (image = data: URL of the SVG).
    [HttpGet]
    [Authorize(Policy = AdminPermissions.Policy.TaxInvoicesSync)]
    public async Task<IActionResult> TaxInvoiceCaptcha(Guid id, [FromServices] TaxInvoiceSync sync, CancellationToken ct)
    {
        if (await customers.GetAsync(id) is null) return NotFound();
        try
        {
            var captcha = await sync.CaptchaAsync(ct);
            Response.Headers.CacheControl = "no-store";
            return Json(new { key = captcha.Key, image = "data:image/svg+xml;base64," + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(captcha.Svg)) });
        }
        catch (GdtPortalException ex)
        {
            return StatusCode(StatusCodes.Status502BadGateway, new { error = ex.Message });
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AdminPermissions.Policy.TaxInvoicesSync)]
    public async Task<IActionResult> SyncTaxInvoices(Guid id, [FromForm] DateOnly? from, [FromForm] DateOnly? to, [FromForm] string? direction, [FromForm] bool downloadXml,
        [FromForm] string? captchaKey, [FromForm] string? captchaValue, [FromServices] TaxInvoiceSync sync, CancellationToken ct)
    {
        var customer = await customers.GetAsync(id);
        if (customer is null) return NotFound();
        if (ActorOrNull() is not Guid actor) return Forbid();
        if (from is null || to is null) return TaxInvoiceRedirect(id, null, null, null, error: "Chọn từ ngày và đến ngày.");
        if (PeriodError(from.Value, to.Value) is string periodError) return TaxInvoiceRedirect(id, from, to, direction, error: periodError);
        IReadOnlyList<GdtInvoiceDirection> directions = direction switch
        {
            TaxInvoiceDirections.Sold => [GdtInvoiceDirection.Sold],
            TaxInvoiceDirections.Purchase => [GdtInvoiceDirection.Purchase],
            _ => [GdtInvoiceDirection.Purchase, GdtInvoiceDirection.Sold]
        };
        try
        {
            if (sync.SessionExpiresAt(actor, id) is null)
            {
                if (string.IsNullOrWhiteSpace(captchaKey) || string.IsNullOrWhiteSpace(captchaValue))
                    return TaxInvoiceRedirect(id, from, to, direction, error: "Nhập mã captcha để đăng nhập cổng thuế.");
                var login = await sync.LoginAsync(id, actor, HttpContext.Connection.RemoteIpAddress?.ToString(), captchaKey, captchaValue, ct);
                if (!login.Ok) return TaxInvoiceRedirect(id, from, to, direction, error: login.Message);
            }
            var result = await sync.SyncAsync(id, actor, from.Value, to.Value, directions, downloadXml, ct);
            return TaxInvoiceRedirect(id, from, to, direction, success: result.Status == "SUCCEEDED" ? result.Message : null, error: result.Status == "SUCCEEDED" ? null : result.Message);
        }
        catch (SqlException ex)
        {
            logger.LogWarning(ex, "Tax invoice sync failed for customer {CustomerId}.", id);
            return TaxInvoiceRedirect(id, from, to, direction, error: TaxInvoiceStoreUnavailable);
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AdminPermissions.Policy.TaxInvoicesSync)]
    public async Task<IActionResult> TaxInvoiceMissingXml(Guid id, [FromForm] DateOnly? from, [FromForm] DateOnly? to, [FromForm] string? direction, [FromServices] TaxInvoiceSync sync, CancellationToken ct)
    {
        if (await customers.GetAsync(id) is null) return NotFound();
        if (ActorOrNull() is not Guid actor) return Forbid();
        var (f, t) = Period(from, to);
        try
        {
            var result = await sync.DownloadMissingXmlAsync(id, actor, f, t, ct);
            return TaxInvoiceRedirect(id, f, t, direction, success: result.Status == "SUCCEEDED" ? result.Message : null, error: result.Status == "SUCCEEDED" ? null : result.Message);
        }
        catch (SqlException ex)
        {
            logger.LogWarning(ex, "Tax invoice XML download failed for customer {CustomerId}.", id);
            return TaxInvoiceRedirect(id, f, t, direction, error: TaxInvoiceStoreUnavailable);
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AdminPermissions.Policy.TaxInvoicesSync)]
    public async Task<IActionResult> TaxInvoiceLogout(Guid id, [FromServices] TaxInvoiceSync sync)
    {
        if (await customers.GetAsync(id) is null) return NotFound();
        if (ActorOrNull() is not Guid actor) return Forbid();
        sync.EndSession(actor, id);
        TempData["Success"] = "Đã đóng phiên đăng nhập cổng thuế trên TAPortal.";
        return RedirectToAction(nameof(TaxInvoices), new { id });
    }

    [HttpGet]
    [Authorize(Policy = AdminPermissions.Policy.TaxInvoicesView)]
    public async Task<IActionResult> TaxInvoiceXml(Guid id, Guid invoiceId, [FromServices] ITaxInvoiceStore store)
    {
        try
        {
            var file = await store.GetXmlAsync(id, invoiceId);
            return file is null ? NotFound() : File(file.Content, "application/xml", file.FileName);
        }
        catch (SqlException ex)
        {
            logger.LogWarning(ex, "Tax invoice XML unavailable for customer {CustomerId}.", id);
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    }

    // Every stored XML of the period in one ZIP (BANRA_/MUAVAO_ file names), at most 2 000 files.
    [HttpGet]
    [Authorize(Policy = AdminPermissions.Policy.TaxInvoicesView)]
    public async Task<IActionResult> TaxInvoiceXmlZip(Guid id, DateOnly? from, DateOnly? to, string? direction, [FromServices] ITaxInvoiceStore store)
    {
        var customer = await customers.GetAsync(id);
        if (customer is null) return NotFound();
        var (f, t) = Period(from, to);
        IReadOnlyList<(TaxInvoiceRow Row, byte[] Xml)> files;
        try { files = await store.XmlFilesAsync(id, direction is TaxInvoiceDirections.Sold or TaxInvoiceDirections.Purchase ? direction : null, f, t, 2000); }
        catch (SqlException ex)
        {
            logger.LogWarning(ex, "Tax invoice XML zip unavailable for customer {CustomerId}.", id);
            return TaxInvoiceRedirect(id, f, t, direction, error: TaxInvoiceStoreUnavailable);
        }
        if (files.Count == 0) return TaxInvoiceRedirect(id, f, t, direction, error: "Chưa có file XML nào trong kỳ đã chọn.");
        var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
        {
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (row, xml) in files)
            {
                var name = TaxInvoiceSync.FileName(row);
                for (var n = 2; !used.Add(name); n++) name = Path.GetFileNameWithoutExtension(TaxInvoiceSync.FileName(row)) + "_" + n + ".xml";
                var entry = archive.CreateEntry(name, CompressionLevel.Fastest);
                await using var s = entry.Open();
                await s.WriteAsync(xml);
            }
        }
        zip.Position = 0;
        return File(zip, "application/zip", $"HoaDon_{customer.Code}_{f:yyyyMMdd}-{t:yyyyMMdd}.zip");
    }

    // Default: from the first day of last month to today (Vietnam time).
    private static (DateOnly From, DateOnly To) Period(DateOnly? from, DateOnly? to)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        var t = to ?? today;
        var f = from ?? new DateOnly(t.Year, t.Month, 1).AddMonths(-1);
        return f <= t ? (f, t) : (t, f);
    }

    private static string? PeriodError(DateOnly from, DateOnly to)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        if (from > to) return "Từ ngày phải trước đến ngày.";
        if (to > today) return "Đến ngày không được sau hôm nay.";
        if (to.DayNumber - from.DayNumber + 1 > TaxInvoicePeriods.MaxDays) return $"Mỗi lần tải tối đa {TaxInvoicePeriods.MaxDays} ngày (khoảng một quý). Chia kỳ nhỏ hơn.";
        return null;
    }

    private IActionResult TaxInvoiceRedirect(Guid id, DateOnly? from, DateOnly? to, string? direction, string? success = null, string? error = null)
    {
        if (success is not null) TempData["Success"] = success;
        if (error is not null) TempData["Error"] = error;
        return RedirectToAction(nameof(TaxInvoices), new { id, from = from?.ToString("yyyy-MM-dd"), to = to?.ToString("yyyy-MM-dd"), direction });
    }
}
