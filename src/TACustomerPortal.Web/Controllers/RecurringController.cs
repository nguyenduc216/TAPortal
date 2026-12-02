using Microsoft.AspNetCore.Mvc;
using TACustomerPortal.Web.Models;
using TACustomerPortal.Web.Security;
using TACustomerPortal.Web.Services;

namespace TACustomerPortal.Web.Controllers;

/// <summary>
/// "Thu định kỳ" (operator 2026-12-02): one table of buyers billed every month. Each month the seller reviews it, updates a
/// buyer's amount or description, makes the month's QRs and sends them by Zalo, seeing the send status per buyer. Buyers who
/// still owe money wait in "Công nợ" until the seller bills them for this month anyway ("Chỉ thu tháng này") or gathers the
/// debt with "Thu gộp công nợ". Everyone in the company sees the table; changes need OWNER/ADMIN, as for orders.
/// </summary>
public sealed class RecurringController(ICurrentCustomerContext customer, IRecurringStore recurring, RecurringBilling billing, IPaymentStore store, TimeProvider clock)
    : CustomerAreaController(customer)
{
    public async Task<IActionResult> Index(string? tab, string? period)
    {
        if (await Current() is not { } m) return SelectCustomer();
        var now = clock.GetUtcNow().UtcDateTime;
        var thisPeriod = RecurringMath.Period(now);
        var board = await billing.BoardAsync(m.CustomerId, RecurringMath.Parse(period) ?? thisPeriod);
        var vmTab = RecurringTabs.Normalize(tab);
        var rows = vmTab == RecurringTabs.Debt ? board.Debtors : vmTab == RecurringTabs.Paused ? [] : board.Month;
        var settings = await store.SettingsAsync(m.CustomerId);
        return View(new RecurringVm(m, CanManage(m), await store.MerchantIdAsync(m.CustomerId) is not null, vmTab, board, thisPeriod, DateOnly.FromDateTime(now.AddHours(7)),
            (await store.ContactsAsync(m.CustomerId)).Where(c => c.IsActive).ToList(), await billing.ZaloAsync(rows, HttpContext.RequestAborted),
            Math.Clamp((int)Math.Ceiling(settings.DefaultQrExpireMinutes / 1440d), 1, 30)));
    }

    /// <summary>Adds a buyer to the table, or updates its plan ("cập nhật thẻ"): from now on, for months whose QR is not made yet.</summary>
    [HttpPost]
    public async Task<IActionResult> SavePlan(RecurringPlanInput input, string? period, string? tab)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        var back = RedirectToAction(nameof(Index), new { tab, period });
        var existing = input.Id is Guid id ? await recurring.PlanAsync(m.CustomerId, id) : null;
        if (input.Id is not null && existing is null) return NotFound();
        var content = input.Content?.Trim() ?? "";
        string? error = null;
        if (input.ContactId is not Guid contactId || await store.ContactAsync(m.CustomerId, contactId) is not { IsActive: true }) error = "Chọn khách hàng đang sử dụng.";
        else if (content.Length is 0 or > RecurringMath.MaxContent) error = $"Nhập nội dung thu (tối đa {RecurringMath.MaxContent} ký tự).";
        else if (input.Amount is not > 0 || input.Amount > 999_999_999_999 || decimal.Truncate(input.Amount.Value) != input.Amount) error = "Số tiền là số đồng, lớn hơn 0.";
        else if (!OrderMath.IsTaxRate(input.TaxRate)) error = "Thuế suất không hợp lệ.";
        else if (input.SendDay is not (>= 1 and <= 31)) error = "Ngày gửi hằng tháng từ 1 đến 31.";
        if (error is not null)
        {
            Flash(error, error: true);
            return back;
        }
        var plan = new RecurringPlan(existing?.Id ?? Guid.Empty, input.ContactId!.Value, content, input.Amount!.Value, input.TaxRate, input.SendDay!.Value, existing?.IsActive ?? true);
        await recurring.SavePlanAsync(m.CustomerId, plan, Actor);
        var name = (await store.ContactAsync(m.CustomerId, plan.ContactId))!.Name;
        Flash(existing is null ? $"Đã thêm {name} vào danh sách thu định kỳ."
            : $"Đã cập nhật thẻ của {name}. Áp dụng cho các tháng chưa tạo QR; đơn đã tạo QR giữ nguyên số tiền.");
        return back;
    }

    [HttpPost]
    public async Task<IActionResult> SetActive(Guid id, bool active, string? period, string? tab)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        if (await recurring.PlanAsync(m.CustomerId, id) is null) return NotFound();
        await recurring.SetPlanActiveAsync(m.CustomerId, id, active, Actor);
        Flash(active ? "Đã thu định kỳ trở lại." : "Đã tạm ngưng: khách hàng chuyển sang thẻ Tạm ngưng, không tạo QR cho đến khi thu trở lại.");
        return RedirectToAction(nameof(Index), new { tab, period });
    }

    /// <summary>A buyer still owing money is billed for this month anyway (moves to the month table), or goes back to "Công nợ".</summary>
    [HttpPost]
    public async Task<IActionResult> BillThisMonth(Guid id, bool value, string? period, string? tab)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        if (await recurring.PlanAsync(m.CustomerId, id) is null) return NotFound();
        var month = RecurringMath.Parse(period) ?? RecurringMath.Period(clock.GetUtcNow().UtcDateTime);
        var run = await recurring.EnsureRunAsync(m.CustomerId, id, month);
        await recurring.SetBillDespiteDebtAsync(m.CustomerId, run.Id, value, Actor);
        Flash(value ? $"Đã chuyển sang bảng tháng {RecurringMath.Label(month)}: chỉ tạo QR cho tháng này, khoản nợ cũ giữ nguyên."
            : "Đã chuyển lại thẻ Công nợ.");
        return RedirectToAction(nameof(Index), new { tab, period = RecurringMath.Input(month) });
    }

    /// <summary>"Tạo QR" / "Tạo QR và gửi Zalo" / "Gửi Zalo" for the ticked rows of the month table.</summary>
    [HttpPost]
    public async Task<IActionResult> Run(List<Guid> planIds, string? period, string? act, int? qrDays)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        var month = RecurringMath.Parse(period) ?? RecurringMath.Period(clock.GetUtcNow().UtcDateTime);
        var back = RedirectToAction(nameof(Index), new { period = RecurringMath.Input(month) });
        if (planIds.Count == 0)
        {
            Flash("Chọn ít nhất một khách hàng trong bảng.", error: true);
            return back;
        }
        if (planIds.Count > RecurringBilling.MaxRows)
        {
            Flash($"Mỗi lần tối đa {RecurringBilling.MaxRows} khách hàng.", error: true);
            return back;
        }
        var messages = new List<string>();
        var problems = new List<string>();
        if (act is "qr" or "qr-zalo")
        {
            if (qrDays is not (>= 1 and <= 30))
            {
                Flash(QrLifetime.RangeMessage, error: true);
                return back;
            }
            var made = await billing.MakeQrsAsync(m.CustomerId, planIds, month, qrDays.Value * 1440, Actor);
            messages.Add($"Đã tạo {made.Done} mã QR tháng {RecurringMath.Label(month)}.");
            problems.AddRange(made.Problems);
        }
        if (act is "zalo" or "qr-zalo")
        {
            var sent = await billing.SendZaloAsync(m.CustomerId, planIds, month, Actor, HttpContext.RequestAborted);
            messages.Add($"Đã gửi {sent.Done} mã QR qua Zalo.");
            // After "Tạo QR và gửi Zalo" a row whose QR failed is already reported once.
            problems.AddRange(sent.Problems.Where(p => !problems.Any(q => q.StartsWith(p.Split(':')[0] + ":", StringComparison.Ordinal))).ToList());
        }
        if (messages.Count == 0) return BadRequest();
        Flash(string.Join(" ", messages) + (problems.Count == 0 ? "" : $" Chưa xong {problems.Count} khách: " + string.Join("; ", problems.Take(10)) + (problems.Count > 10 ? "; …" : ".")),
            error: problems.Count > 0);
        return back;
    }
}
