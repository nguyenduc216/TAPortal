using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TACustomerPortal.Web.Models;
using TACustomerPortal.Web.Services;
using TAPortal.Shared;
using TAPortal.Integrations.Branding;
using TAPortal.Integrations;
using TAPortal.Integrations.Tingee;

namespace TACustomerPortal.Web.Controllers;

/// <summary>
/// Public payment page of one order (/pay/{token}), for the company's customer to scan: both logos, the order, the tax code
/// and invoice name (which the payer may correct until the invoice is issued), the QR, the amount and a countdown. Only the
/// random page token opens it; nothing else of the company is reachable from here.
/// </summary>
[AllowAnonymous, Route("pay/{token}"), EnableRateLimiting("pay"), PaymentsDataUnavailable]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class PayController(IOrderPageStore pages, ILogoStore logos, IPaymentStore store, OrderPayments payments, TimeProvider clock) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string token)
    {
        if (await Find(token) is not { } page) return NotFound();
        var order = await store.OrderAsync(page.CustomerId, page.OrderId);
        if (order is null) return NotFound();
        // A QR that disappeared at the bank is replaced before the payer sees it (operator 2026-11-13).
        order = await payments.EnsureLiveQrAsync(page.CustomerId, order, QrLiveness.SystemActor);
        return View(await Vm(token, page, order, null));
    }

    /// <summary>
    /// The open QR as a PNG picture (operator 2026-11-30): a link to an image the seller can send or paste where a picture is
    /// needed (Zalo reads a QR from a picture, not from a web page). Not found once the order is paid, cancelled or expired.
    /// </summary>
    [HttpGet("qr.png")]
    public async Task<IActionResult> QrPng(string token)
    {
        if (await Find(token) is not { } page || await store.OrderAsync(page.CustomerId, page.OrderId) is not { } order) return NotFound();
        // Every opening checks the QR at the bank (no 5-minute pause): a picture is a snapshot, so it must carry a live code.
        order = await payments.EnsureLiveQrAsync(page.CustomerId, order, QrLiveness.SystemActor, always: true);
        var status = OrderMath.EffectiveStatus(order, clock.GetUtcNow().UtcDateTime);
        // No open QR (expired, paid, cancelled): a card that says so instead of a code (operator 2026-12-01).
        if (status is not (OrderStatus.Awaiting or OrderStatus.Partial) || order.QrPayload is null)
            return File(QrPicture.Card(null, QrPictureInfo.From(await Vm(token, page, order, null)), QrPicture.StateText(status)), "image/png");
        // The full picture (seller, "Kính gửi", amount, transfer details), as the payment page's "Tải ảnh mã QR"; inline.
        return File(QrPicture.Png(order.QrPayload, QrPictureInfo.From(await Vm(token, page, order, null))), "image/png");
    }

    /// <summary>
    /// The link-preview picture (og:image, operator 2026-12-01): the current QR as a 1200 × 630 card, or what replaced it.
    /// Zalo shows a picture with a VietQR with "Chuyển khoản"; ?v= changes with each new QR so its cache is refreshed.
    /// </summary>
    [HttpGet("card.png")]
    public async Task<IActionResult> CardPng(string token)
    {
        if (await Find(token) is not { } page || await store.OrderAsync(page.CustomerId, page.OrderId) is not { } order) return NotFound();
        order = await payments.EnsureLiveQrAsync(page.CustomerId, order, QrLiveness.SystemActor, always: true);
        var status = OrderMath.EffectiveStatus(order, clock.GetUtcNow().UtcDateTime);
        var open = status is OrderStatus.Awaiting or OrderStatus.Partial && order.QrPayload is not null;
        var info = QrPictureInfo.From(await Vm(token, page, order, null));
        return File(QrPicture.Card(open ? order.QrPayload : null, info, open ? null : QrPicture.StateText(status)), "image/png");
    }

    /// <summary>
    /// Operator 2026-12-03: the invoice is shown in the payment page itself (#invoice); links already sent to /invoice land there.
    /// Operator 2026-12-29: a preview draft has its own page here, with the invoice only (no QR, no transfer).
    /// </summary>
    [HttpGet("invoice")]
    public async Task<IActionResult> InvoiceView(string token)
    {
        if (await Find(token) is { } page && await store.OrderAsync(page.CustomerId, page.OrderId) is { } order
            && PayInvoiceView.IsPreview(order) && PayInvoiceView.ShowsDraft(order) && order.InvoiceCode is not null)
            return View("Draft", await Vm(token, page, order, null));
        return Redirect(Url.Action(nameof(Index), new { token }) + "#invoice");
    }

    /// <summary>
    /// The issued e-invoice as a PDF, read inline by the payment page to draw it (operator 2026-12-02/03; Zalo's in-app browser
    /// cannot open a PDF itself). Only an issued invoice of this order, or (INVOICE-DRAFT-CONFIRM, operator 2026-12-09) a draft
    /// made for the buyer to check; a draft left because signing failed stays with the seller.
    /// </summary>
    [HttpGet("invoice.pdf")]
    public async Task<IActionResult> InvoicePdf(string token)
    {
        if (await Find(token) is not { } page || await store.OrderAsync(page.CustomerId, page.OrderId) is not { } order
            || !PayInvoiceView.ShowsPdf(order) || order.InvoiceCode is not string code) return NotFound();
        var result = await InvoicePdfs.FetchAsync(HttpContext.RequestServices, store, page.CustomerId, code, HttpContext.RequestAborted);
        if (result.Pdf is { } pdf) return File(pdf, "application/pdf");
        // The seller's reason may name their invoice software or setup: the buyer gets a plain message.
        TempData["Error"] = "Chưa mở được hóa đơn lúc này. Vui lòng thử lại sau ít phút, hoặc liên hệ người bán.";
        return PayInvoiceView.IsPreview(order) ? RedirectToAction(nameof(InvoiceView), new { token }) : Redirect(Url.Action(nameof(Index), new { token }) + "#invoice");
    }

    /// <summary>Operator 2026-12-03: "Tải hóa đơn PDF" on the payment page asks for the picture captcha (as the lookup at /pay).</summary>
    [HttpPost("invoice/download"), EnableRateLimiting("lookup")]
    public async Task<IActionResult> InvoiceDownload(string token, string? captchaAnswer, [FromServices] PayCaptcha captcha)
    {
        var passed = captcha.Check(Request.Cookies[PayCaptcha.Cookie], captchaAnswer);
        Response.Cookies.Delete(PayCaptcha.Cookie, new CookieOptions { Path = "/pay" });
        if (await Find(token) is not { } page || await store.OrderAsync(page.CustomerId, page.OrderId) is not { } order
            || order.InvoiceStatus != OrderInvoiceStatus.Issued || order.InvoiceCode is not string code) return NotFound();
        if (!passed)
        {
            TempData["Error"] = "Mã xác nhận không đúng hoặc đã hết hạn. Vui lòng nhập mã mới để tải hóa đơn.";
            return Redirect(Url.Action(nameof(Index), new { token }) + "#invoice");
        }
        var result = await InvoicePdfs.FetchAsync(HttpContext.RequestServices, store, page.CustomerId, code, HttpContext.RequestAborted);
        if (result.Pdf is { } pdf) return File(pdf, "application/pdf", $"Hoa-don-{order.OrderNo}.pdf");
        // The seller's reason may name their invoice software or setup: the buyer gets a plain message.
        TempData["Error"] = "Chưa mở được hóa đơn lúc này. Vui lòng thử lại sau ít phút, hoặc liên hệ người bán.";
        return Redirect(Url.Action(nameof(Index), new { token }) + "#invoice");
    }

    /// <summary>
    /// INVOICE-DRAFT-CONFIRM (operator 2026-12-09): the buyer agreed (in the page's confirmation box) that the draft e-invoice is
    /// correct. The answer is kept, then the draft is signed and issued when the seller's invoice software allows it; otherwise
    /// the seller signs it. The issued invoice then reaches the buyer by Zalo with the same link.
    /// </summary>
    [HttpPost("invoice/confirm"), EnableRateLimiting("lookup")]
    public async Task<IActionResult> InvoiceConfirm(string token, [FromServices] OrderInvoicer invoicer)
    {
        if (await Find(token) is not { } page || await store.OrderAsync(page.CustomerId, page.OrderId) is null) return NotFound();
        var result = await invoicer.BuyerConfirmAsync(page.CustomerId, page.OrderId, HttpContext.RequestAborted);
        // The seller's reasons may name their invoice software: the buyer gets plain messages.
        TempData[result is null ? "Error" : "Success"] = result is null
            ? "Hóa đơn này không còn chờ xác nhận. Vui lòng tải lại trang."
            : result.Issued ? "Cảm ơn quý khách đã xác nhận. Hóa đơn điện tử đã được ký và phát hành."
            : "Cảm ơn quý khách đã xác nhận. Người bán sẽ ký và phát hành hóa đơn; quý khách sẽ nhận được hóa đơn qua Zalo.";
        return Redirect(Url.Action(nameof(Index), new { token }) + "#invoice");
    }

    /// <summary>INVOICE-DRAFT-CONFIRM: the buyer says the draft is not correct and what to change; the seller sees it on the order.</summary>
    [HttpPost("invoice/wrong"), EnableRateLimiting("lookup")]
    public async Task<IActionResult> InvoiceWrong(string token, string? note, [FromServices] IOrderInvoiceStore invoices)
    {
        if (await Find(token) is not { } page || await store.OrderAsync(page.CustomerId, page.OrderId) is null) return NotFound();
        note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (note is null)
        {
            TempData["Error"] = "Vui lòng ghi rõ thông tin nào chưa đúng để người bán sửa lại.";
            return Redirect(Url.Action(nameof(Index), new { token }) + "#invoice");
        }
        var saved = await invoices.BuyerCheckAsync(page.CustomerId, page.OrderId, confirmed: false, note.Length <= InvoiceBuyerChecks.NoteMax ? note : note[..InvoiceBuyerChecks.NoteMax], HttpContext.RequestAborted);
        TempData[saved ? "Success" : "Error"] = saved
            ? "Đã gửi cho người bán. Người bán sẽ sửa và gửi lại hóa đơn nháp để quý khách xác nhận."
            : "Hóa đơn này không còn chờ xác nhận. Vui lòng tải lại trang.";
        return Redirect(Url.Action(nameof(Index), new { token }) + "#invoice");
    }

    /// <summary>Polled by the page while the QR is open (same shape as the portal's order status).</summary>
    [HttpGet("status")]
    public async Task<IActionResult> Status(string token)
    {
        if (await Find(token) is not { } page || await store.OrderAsync(page.CustomerId, page.OrderId) is not { } order) return NotFound();
        return Json(new { status = OrderMath.EffectiveStatus(order, clock.GetUtcNow().UtcDateTime), paid = order.PaidAmount, amount = order.Amount });
    }

    /// <summary>side = seller (the company) or buyer (the company's customer on the order).</summary>
    [HttpGet("logo/{side}")]
    public async Task<IActionResult> Logo(string token, string side)
    {
        if (await Find(token) is not { } page) return NotFound();
        Guid? buyer = null;
        if (side == "buyer")
        {
            if (await store.OrderAsync(page.CustomerId, page.OrderId) is not { ContactId: Guid contact }) return NotFound();
            buyer = contact;
        }
        else if (side != "seller") return NotFound();
        return await logos.LogoAsync(page.CustomerId, buyer) is { } logo ? LogoFile(this, logo) : NotFound();
    }

    [HttpPost("invoice"), EnableRateLimiting("lookup")]
    public async Task<IActionResult> Invoice(string token, PayInvoiceInput input, [FromServices] ITaxCodeLookup lookup, [FromServices] OrderInvoicer invoicer)
    {
        if (await Find(token) is not { } page) return NotFound();
        var order = await store.OrderAsync(page.CustomerId, page.OrderId);
        if (order is null) return NotFound();
        if (!await BuyerMayEdit(page, order))
        {
            TempData["Error"] = "Thông tin xuất hóa đơn của đơn hàng này do người bán cung cấp, không thể thay đổi tại đây.";
            return Redirect(Url.Action(nameof(Index), new { token })! + "#invoice");
        }
        // Operator 2026-11-06: only a tax code found in the business register is saved, with its registered name.
        input.TaxCode = TaxCodeRules.Normalize(input.TaxCode);
        ModelState.Clear();
        if (input.TaxCode is null) ModelState.AddModelError(nameof(input.TaxCode), "Nhập mã số thuế để xuất hóa đơn.");
        else if (!TaxCodeRules.IsLookupable(input.TaxCode)) ModelState.AddModelError(nameof(input.TaxCode), "Mã số thuế doanh nghiệp gồm 10 chữ số (chi nhánh: 10 chữ số-3 chữ số).");
        else
        {
            var found = await lookup.LookupAsync(input.TaxCode, HttpContext.RequestAborted);
            if (found.Info is { } info) input.Name = info.Name;
            else ModelState.AddModelError(nameof(input.TaxCode), found.Status == TaxCodeLookupStatus.NotFound
                ? "Không tìm thấy mã số thuế này trong đăng ký kinh doanh. Vui lòng kiểm tra lại."
                : "Tạm thời chưa tra cứu được mã số thuế. Vui lòng thử lại sau ít phút.");
        }
        if (!ModelState.IsValid)
        {
            Response.StatusCode = StatusCodes.Status400BadRequest;
            return View("Index", await Vm(token, page, order, input));
        }
        var saved = await pages.SaveInvoiceBuyerAsync(token, input.TaxCode, input.Name);
        // The draft the buyer is looking at follows the new details; when it cannot be updated now the real invoice still uses them.
        if (saved && PayInvoiceView.IsPreview(order)) await invoicer.PreviewDraftAsync(page.CustomerId, page.OrderId, HttpContext.RequestAborted);
        TempData[saved ? "Success" : "Error"] = saved ? "Đã lưu thông tin xuất hóa đơn." : "Hóa đơn của đơn hàng này đã được xuất hoặc đơn đã hủy: không thể thay đổi thông tin.";
        return Redirect(Url.Action(nameof(Index), new { token })! + "#invoice");
    }

    /// <summary>Logo response shared with the signed-in pages: the stored type only, never sniffed, cached briefly.</summary>
    internal static IActionResult LogoFile(ControllerBase controller, LogoImage logo)
    {
        controller.Response.Headers.CacheControl = "private, max-age=300";
        controller.Response.Headers["X-Content-Type-Options"] = "nosniff";
        return controller.File(logo.Data, logo.ContentType);
    }

    /// <summary>
    /// The payer may give the invoice details only for an order created without them: no buyer, or a buyer without a tax
    /// code. A buyer the seller recorded with a tax code is invoiced as recorded.
    /// </summary>
    private async Task<bool> BuyerMayEdit(PayPageOrder page, Order order) =>
        order.ContactId is not Guid c || (await store.ContactAsync(page.CustomerId, c))?.TaxCode is null;

    /// <summary>
    /// SERVICE-PACKAGES phase 7: the order's payment request ("phiếu đề nghị thanh toán") in the company's default template, to
    /// print or save as PDF. Same token rule as the page; the template HTML is sanitised and every value encoded.
    /// </summary>
    [HttpGet("phieu")]
    public async Task<IActionResult> PaymentRequest(string token, [FromServices] PaymentRequestPrinter printer)
    {
        if (await Find(token) is not { } page || await store.OrderAsync(page.CustomerId, page.OrderId) is not { } order) return NotFound();
        order = await payments.EnsureLiveQrAsync(page.CustomerId, order, QrLiveness.SystemActor);
        var status = OrderMath.EffectiveStatus(order, clock.GetUtcNow().UtcDateTime);
        var contact = order.ContactId is Guid c ? await store.ContactAsync(page.CustomerId, c) : null;
        var bank = order.BankAccountId is Guid b ? await store.BankAccountAsync(page.CustomerId, b) : null;
        var template = PaymentRequestPrinter.Pick(await printer.ChoicesAsync(page.CustomerId), null);
        var payUrl = TAPortal.Integrations.Notifications.PublicPayLinks.Url(HttpContext.RequestServices.GetService<IConfiguration>(), "/pay/" + token);
        var data = PaymentRequestData.FromOrder(order, status, contact, bank, await printer.SellerAsync(page.CustomerId, page.SellerName), await printer.LogoAsync(page.CustomerId), payUrl);
        return View("~/Views/PaymentRequests/Print.cshtml", new PaymentRequestPrintVm($"Phiếu đề nghị thanh toán {order.OrderNo}", PaymentRequestRenderer.Render(template, data),
            null, null, "/pay/" + token, Public: true));
    }

    private Task<PayPageOrder?> Find(string token) =>
        token.Length is >= 20 and <= 40 && token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ? pages.FindAsync(token) : Task.FromResult<PayPageOrder?>(null);

    private async Task<PayPageVm> Vm(string token, PayPageOrder page, Order order, PayInvoiceInput? posted)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var status = OrderMath.EffectiveStatus(order, now);
        var contact = order.ContactId is Guid c ? await store.ContactAsync(page.CustomerId, c) : null;
        var bank = order.BankAccountId is Guid b ? await store.BankAccountAsync(page.CustomerId, b) : null;
        var open = status is OrderStatus.Awaiting or OrderStatus.Partial;
        var sellerLogo = await logos.LogoVersionAsync(page.CustomerId, null);
        var buyerLogo = contact is null ? null : await logos.LogoVersionAsync(page.CustomerId, contact.Id);
        var qrKey = order.QrAccount ?? bank?.ReceiveAccount;
        var qrOnly = qrKey is not null && !qrKey.All(char.IsAsciiDigit) && !string.IsNullOrWhiteSpace(bank?.AccountNumber);
        var defaults = new PayInvoiceInput
        {
            TaxCode = page.InvoiceBuyerTaxCode ?? contact?.TaxCode,
            Name = page.InvoiceBuyerName ?? (contact is null ? null : contact.LegalName ?? contact.Name)
        };
        return new PayPageVm(token, page.SellerName, page.SellerTaxCode, sellerLogo is { } s ? LogoImage.Version(s) : null, contact?.Name,
            buyerLogo is { } bl ? LogoImage.Version(bl) : null, order, status, open && order.QrPayload is not null ? QrImage.Svg(order.QrPayload) : null,
            bank?.BankName, qrOnly ? bank!.AccountNumber : qrKey, now,
            (order.InvoiceStatus is OrderInvoiceStatus.None or OrderInvoiceStatus.Failed || PayInvoiceView.IsPreview(order)) && status is not (OrderStatus.Cancelled or OrderStatus.CancelledPaid)
                && contact?.TaxCode is null,
            page.InvoiceBuyerUpdatedAt, defaults, posted ?? defaults, open ? BankAppLinks.Read(order.QrPayload) : null, bank?.AccountName, qrOnly);
    }
}
