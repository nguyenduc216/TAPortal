using Microsoft.AspNetCore.Mvc;
using TACustomerPortal.Web.Models;
using TACustomerPortal.Web.Security;
using TACustomerPortal.Web.Services;
using TAPortal.Integrations.Notifications;
using TAPortal.Shared;

namespace TACustomerPortal.Web.Controllers;

/// <summary>
/// SERVICE-PACKAGES phase 7 (operator 2026-12-03): "Mẫu phiếu đề nghị thanh toán". Every member prints the payment request
/// of an order or a collection; OWNER/ADMIN manage the workspace's templates: pick and adjust a library template, or upload
/// their own form (Word, Excel, PDF) which is analysed into a template they check and approve. The plan limits custom templates.
/// </summary>
public sealed class PaymentRequestsController(ICurrentCustomerContext customer, IPaymentRequestTemplateStore templates, PaymentRequestPrinter printer,
    IServicePackageStore packages, IPaymentRequestAnalyzer analyzer, PaymentRequestAnalysisQuota quota, TimeProvider clock, ILogger<PaymentRequestsController> logger)
    : CustomerAreaController(customer)
{
    public async Task<IActionResult> Index()
    {
        if (await Current() is not { } m) return SelectCustomer();
        var (limit, used) = await QuotaAsync(m.CustomerId);
        return View(new PaymentRequestsVm(m, CanManage(m), await templates.TemplatesAsync(m.CustomerId), limit, used, analyzer.IsConfigured));
    }

    /// <summary>Takes a library template into the workspace (its own copy of the title, colour, texts and signer).</summary>
    [HttpPost]
    public async Task<IActionResult> UseLibrary(string code)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        if (PaymentRequestLibrary.Find(code) is not { } item) return NotFound();
        var id = await templates.CreateAsync(m.CustomerId, new PaymentRequestTemplate(Guid.Empty, item.Name, PaymentRequestKinds.Library, item.Code, null, item.Accent,
            null, null, null, null, true, null, null, PaymentRequestStatus.Ready, null, null, null, null, null, false, default, null), null, null, Actor);
        Flash($"Đã thêm \"{item.Name}\" vào mẫu của doanh nghiệp. Chỉnh tiêu đề, màu, lời văn rồi lưu.");
        return RedirectToAction(nameof(Edit), new { id });
    }

    /// <summary>Uploads the company's own form; it is analysed at once and kept as a draft to check and approve.</summary>
    [HttpPost]
    [RequestSizeLimit(PaymentRequestRules.MaxFileBytes + 64 * 1024)]
    public async Task<IActionResult> Upload(IFormFile? file, string? name)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        var (limit, used) = await QuotaAsync(m.CustomerId);
        if (used >= limit)
        {
            Flash(limit == 0 ? "Gói hiện tại chỉ dùng thư viện mẫu. Nâng gói ở mục Gói dịch vụ để tải mẫu riêng."
                : $"Gói hiện tại cho tối đa {limit} mẫu riêng. Xóa bớt mẫu riêng hoặc nâng gói để thêm.", error: true);
            return RedirectToAction(nameof(Index));
        }
        var ext = Path.GetExtension(file?.FileName ?? "").ToLowerInvariant();
        if (file is null || file.Length == 0) { Flash("Chọn file mẫu phiếu (Word, Excel hoặc PDF).", error: true); return RedirectToAction(nameof(Index)); }
        if (!PaymentRequestRules.FileTypes.TryGetValue(ext, out var contentType)) { Flash("Chỉ nhận file Word (.docx), Excel (.xlsx) hoặc PDF.", error: true); return RedirectToAction(nameof(Index)); }
        if (file.Length > PaymentRequestRules.MaxFileBytes) { Flash("File mẫu tối đa 5 MB.", error: true); return RedirectToAction(nameof(Index)); }
        byte[] data;
        await using (var s = file.OpenReadStream())
        using (var ms = new MemoryStream())
        {
            await s.CopyToAsync(ms, HttpContext.RequestAborted);
            data = ms.ToArray();
        }
        var fileName = Path.GetFileName(file.FileName);
        var title = PaymentRequestRules.Trim(name, 120) ?? PaymentRequestRules.Trim(Path.GetFileNameWithoutExtension(fileName), 120) ?? "Mẫu riêng";
        var draft = new PaymentRequestTemplate(Guid.Empty, title, PaymentRequestKinds.Custom, null, null, null, null, null, null, null, true, null,
            PaymentRequestRules.Trim(fileName, 260), PaymentRequestStatus.Failed, null, null, null, null, null, false, default, null);
        var analysed = await AnalyseAsync(m.CustomerId, draft, ext, data);
        var id = await templates.CreateAsync(m.CustomerId, analysed, data, contentType, Actor);
        Flash(analysed.Status == PaymentRequestStatus.Failed ? "Đã lưu file nhưng chưa dựng được mẫu: " + analysed.AnalysisNote
            : "Đã phân tích mẫu. Xem bản xem thử bên dưới, chỉnh nếu cần rồi bấm \"Duyệt và dùng mẫu này\".", error: analysed.Status == PaymentRequestStatus.Failed);
        return RedirectToAction(nameof(Edit), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> Reanalyse(Guid id)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        if (await templates.TemplateAsync(m.CustomerId, id) is not { IsCustom: true } t || await templates.SourceAsync(m.CustomerId, id) is not { } source) return NotFound();
        var analysed = await AnalyseAsync(m.CustomerId, t with { Status = PaymentRequestStatus.Failed }, Path.GetExtension(source.FileName), source.Data);
        await templates.UpdateAsync(m.CustomerId, analysed, Actor);
        Flash(analysed.Status == PaymentRequestStatus.Failed ? "Chưa dựng được mẫu: " + analysed.AnalysisNote : "Đã phân tích lại mẫu. Kiểm tra bản xem thử rồi duyệt.",
            error: analysed.Status == PaymentRequestStatus.Failed);
        return RedirectToAction(nameof(Edit), new { id });
    }

    [HttpGet]
    public async Task<IActionResult> Edit(Guid id)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        if (await templates.TemplateAsync(m.CustomerId, id) is not { } t) return NotFound();
        return View(new PaymentRequestEditVm(m, t, Input(t), PaymentRequestRules.Problems(t.Html), analyzer.IsConfigured, await SampleAsync(m, t)));
    }

    /// <summary>Saves; with approve=true a custom template becomes usable (READY) once the amount and the QR are placed.</summary>
    [HttpPost]
    public async Task<IActionResult> Edit(Guid id, PaymentRequestInput input, bool approve)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        if (await templates.TemplateAsync(m.CustomerId, id) is not { } t) return NotFound();
        foreach (var (field, error) in PaymentRequestRules.Validate(input, t.IsCustom)) ModelState.AddModelError(field, error);
        var html = t.IsCustom ? PaymentRequestSanitizer.Clean(input.Html) : null;
        var problems = t.IsCustom ? PaymentRequestRules.Problems(html) : [];
        if (approve && problems.Count > 0) ModelState.AddModelError(nameof(input.Html), "Chưa duyệt được: " + string.Join(" ", problems));
        if (!ModelState.IsValid)
        {
            Response.StatusCode = StatusCodes.Status400BadRequest;
            return View(new PaymentRequestEditVm(m, t, input, problems, analyzer.IsConfigured, await SampleAsync(m, t)));
        }
        var status = !t.IsCustom ? PaymentRequestStatus.Ready : approve ? PaymentRequestStatus.Ready : t.Status == PaymentRequestStatus.Ready ? PaymentRequestStatus.Ready : PaymentRequestStatus.Draft;
        if (t.IsCustom && status == PaymentRequestStatus.Ready && problems.Count > 0) status = PaymentRequestStatus.Draft;
        var updated = t with
        {
            Name = input.Name!.Trim(),
            LibraryCode = t.IsCustom ? null : PaymentRequestLibrary.Find(input.LibraryCode)!.Code,
            Title = PaymentRequestRules.Trim(input.Title, 150),
            AccentColor = PaymentRequestRules.Trim(input.AccentColor, 7)?.ToLowerInvariant(),
            Intro = PaymentRequestRules.Trim(input.Intro, 1000),
            // An empty footer is a choice (no closing line); null means "use the default sentence".
            Footer = input.Footer is null ? null : input.Footer.Trim(),
            SignerTitle = PaymentRequestRules.Trim(input.SignerTitle, 150),
            SignerName = PaymentRequestRules.Trim(input.SignerName, 150),
            ShowLines = input.ShowLines,
            Html = html,
            Status = status
        };
        await templates.UpdateAsync(m.CustomerId, updated, Actor);
        Flash(status == PaymentRequestStatus.Ready && t.Status != PaymentRequestStatus.Ready ? $"Đã duyệt mẫu \"{updated.Name}\". Mẫu đã dùng được khi in phiếu." : $"Đã lưu mẫu \"{updated.Name}\".");
        return RedirectToAction(nameof(Edit), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> SetDefault(Guid id)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        Flash(await templates.SetDefaultAsync(m.CustomerId, id, Actor) ? "Đã đặt làm mẫu mặc định. Link thanh toán gửi khách sẽ dùng mẫu này." : "Chỉ đặt mặc định được mẫu đã duyệt.",
            error: false);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Delete(Guid id)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        Flash(await templates.DeleteAsync(m.CustomerId, id, Actor) ? "Đã xóa mẫu." : "Không tìm thấy mẫu.", error: false);
        return RedirectToAction(nameof(Index));
    }

    /// <summary>The file the company uploaded (to compare with the template).</summary>
    [HttpGet]
    public async Task<IActionResult> Source(Guid id)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        if (await templates.SourceAsync(m.CustomerId, id) is not { } s) return NotFound();
        return File(s.Data, s.ContentType, s.FileName);
    }

    /// <summary>Preview with made-up data: a stored template (id) or a library template (library code).</summary>
    [HttpGet]
    public async Task<IActionResult> Preview(Guid? id, string? library)
    {
        if (await Current() is not { } m) return SelectCustomer();
        PaymentRequestTemplate t;
        if (id is Guid g) { if (await templates.TemplateAsync(m.CustomerId, g) is not { } found) return NotFound(); t = found; }
        else if (PaymentRequestLibrary.Find(library) is { } item)
            t = PaymentRequestTemplate.BuiltIn with { Name = item.Name, LibraryCode = item.Code };
        else return NotFound();
        return View("Print", new PaymentRequestPrintVm("Xem thử: " + t.Name, await SampleAsync(m, t), null, null, Url.Action(nameof(Index))));
    }

    /// <summary>The payment request of an order, to print or save as PDF (every member).</summary>
    [HttpGet]
    public async Task<IActionResult> Order(Guid id, Guid? template, [FromServices] IPaymentStore store, [FromServices] IOrderPageStore pages)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (await store.OrderAsync(m.CustomerId, id) is not { } order) return NotFound();
        var status = OrderMath.EffectiveStatus(order, clock.GetUtcNow().UtcDateTime);
        var contact = order.ContactId is Guid c ? await store.ContactAsync(m.CustomerId, c) : null;
        var bank = order.BankAccountId is Guid b ? await store.BankAccountAsync(m.CustomerId, b) : null;
        var token = await pages.TokenAsync(m.CustomerId, order.Id);
        var payUrl = token is null ? null : PublicPayLinks.Url(HttpContext.RequestServices.GetService<IConfiguration>(), Url.Action("Index", "Pay", new { token }));
        var choices = await printer.ChoicesAsync(m.CustomerId);
        var t = PaymentRequestPrinter.Pick(choices, template);
        var data = PaymentRequestData.FromOrder(order, status, contact, bank, new(m.Name, m.TaxCode, m.Address, m.Phone, m.Email), await printer.LogoAsync(m.CustomerId), payUrl);
        return View("Print", new PaymentRequestPrintVm($"Phiếu đề nghị thanh toán {order.OrderNo}", PaymentRequestRenderer.Render(t, data), choices, t.Id,
            Url.Action("Details", "Orders", new { id })));
    }

    /// <summary>The payment request of a payment collection (every member).</summary>
    [HttpGet]
    public async Task<IActionResult> Collection(Guid id, Guid? template, [FromServices] IPaymentStore store, [FromServices] IPaymentCollectionStore collections)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (await collections.CollectionAsync(m.CustomerId, id) is not { } col) return NotFound();
        var status = CollectionMath.EffectiveStatus(col, clock.GetUtcNow().UtcDateTime);
        var contact = col.ContactId is Guid c ? await store.ContactAsync(m.CustomerId, c) : null;
        var bank = col.BankAccountId is Guid b ? await store.BankAccountAsync(m.CustomerId, b) : null;
        var token = await collections.TokenAsync(m.CustomerId, col.Id);
        var payUrl = token is null ? null : PublicPayLinks.Url(HttpContext.RequestServices.GetService<IConfiguration>(), Url.Action("Index", "CollectionPay", new { token }));
        var choices = await printer.ChoicesAsync(m.CustomerId);
        var t = PaymentRequestPrinter.Pick(choices, template);
        var data = PaymentRequestData.FromCollection(col, status, contact, bank, new(m.Name, m.TaxCode, m.Address, m.Phone, m.Email), await printer.LogoAsync(m.CustomerId), payUrl);
        return View("Print", new PaymentRequestPrintVm($"Phiếu đề nghị thanh toán {col.CollectionNo}", PaymentRequestRenderer.Render(t, data), choices, t.Id,
            Url.Action("Details", "Collections", new { id })));
    }

    private async Task<string> SampleAsync(CustomerMembership m, PaymentRequestTemplate t) =>
        PaymentRequestRenderer.Render(t, PaymentRequestData.Sample(new(m.Name, m.TaxCode, m.Address, m.Phone, m.Email), await printer.LogoAsync(m.CustomerId), clock.GetUtcNow().UtcDateTime));

    private static PaymentRequestInput Input(PaymentRequestTemplate t) => new()
    {
        Name = t.Name, LibraryCode = t.LibraryCode, Title = t.Title, AccentColor = t.EffectiveAccent, Intro = t.Intro, Footer = t.Footer,
        SignerTitle = t.SignerTitle, SignerName = t.SignerName, ShowLines = t.ShowLines, Html = t.Html
    };

    private async Task<(int Limit, int Used)> QuotaAsync(Guid customerId)
    {
        var account = await packages.AccountOfAsync(customerId);
        var plan = ServicePackageRules.CurrentPlan(await packages.PurchasesAsync(account, ServicePurchaseStatus.Paid, 100), clock.GetUtcNow().UtcDateTime)?.Plan;
        return (PaymentRequestRules.CustomLimit(plan, await packages.IsUnlimitedAsync(account)), await templates.CustomCountAsync(account));
    }

    /// <summary>
    /// File → template: a file that already has the {{fields}} is used as it is; otherwise the Claude analysis rebuilds it.
    /// Never throws for a bad file or a failed analysis: the template comes back FAILED with the reason in AnalysisNote.
    /// </summary>
    private async Task<PaymentRequestTemplate> AnalyseAsync(Guid customerId, PaymentRequestTemplate t, string ext, byte[] data)
    {
        string? html;
        try { html = PaymentRequestFiles.ToHtml(ext, data); }
        catch (PaymentRequestFiles.FileException ex) { return t with { Status = PaymentRequestStatus.Failed, AnalysisNote = ex.Message }; }

        PaymentRequestAnalysis? result = PaymentRequestPrompt.Direct(html);
        if (result is null && analyzer.IsConfigured)
        {
            var account = await packages.AccountOfAsync(customerId);
            if (!quota.TryTake(account))
                return t with { Status = PaymentRequestStatus.Failed, AnalysisNote = $"Đã phân tích {PaymentRequestRules.MaxAnalysesPerDay} lần trong hôm nay. Vui lòng thử lại vào ngày mai." };
            try { result = await analyzer.AnalyzeAsync(html, html is null ? data : null, HttpContext.RequestAborted); }
            catch (PaymentRequestAiException ex)
            {
                logger.LogWarning(ex, "Payment request analysis failed for {Customer}.", customerId);
                return t with { Status = PaymentRequestStatus.Failed, AnalysisNote = ex.Message, Html = html is null ? t.Html : PaymentRequestSanitizer.Clean(html) };
            }
        }
        if (result is null)
        {
            // No AI: keep what was read so the company can type the {{fields}} into it, or upload the form again with them.
            const string manual = "Chức năng tự nhận diện chưa bật. Hãy gõ các mã trường như {{TenKhachHang}}, {{SoTien}}, {{QR}} vào đúng chỗ trong file rồi tải lại, hoặc chèn trực tiếp vào nội dung mẫu bên dưới.";
            return html is null
                ? t with { Status = PaymentRequestStatus.Failed, AnalysisNote = "File PDF cần chức năng tự nhận diện, hiện chưa bật. Hãy tải mẫu dạng Word hoặc Excel có gõ sẵn các mã trường như {{TenKhachHang}}, {{SoTien}}, {{QR}}." }
                : t with { Status = PaymentRequestStatus.Draft, AnalysisNote = manual, Html = PaymentRequestSanitizer.Clean(html) };
        }
        var clean = PaymentRequestSanitizer.Clean(result.Html);
        var problems = PaymentRequestRules.Problems(clean);
        var note = string.Join(" ", new[] { result.Note }.Concat(problems).Where(s => !string.IsNullOrWhiteSpace(s)));
        return t with
        {
            Status = PaymentRequestStatus.Draft, Html = clean, AnalysisNote = note, AiModel = result.Model,
            AiInputTokens = result.Model is null ? null : (int)Math.Min(int.MaxValue, result.InputTokens),
            AiOutputTokens = result.Model is null ? null : (int)Math.Min(int.MaxValue, result.OutputTokens),
            AiCostUsd = result.Model is null ? null : result.CostUsd
        };
    }
}
