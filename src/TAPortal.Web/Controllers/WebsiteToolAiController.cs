using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TAPortal.Web.Services;
using TAWebsite.Core.Tools;

namespace TAPortal.Web.Controllers;

// Admin → Website TA → Trợ lý AI thuế (/WebsiteToolAi): turns per device / IP / day, model, the Claude API key the public
// website uses, and the usage history (who used it, what they described, outcome, tokens, estimated cost) with filters by
// day, outcome, IP and device. Viewing needs WEBSITE.VIEW; changes need WEBSITE.SETTINGS.EDIT and are audited.
[Authorize(Policy = AdminPermissions.Policy.WebsiteView)]
public sealed class WebsiteToolAiController(ITaxAssistantAdmin admin, WebsiteAiOptions aiOptions, ILogger<WebsiteToolAiController> logger) : Controller
{
    public sealed record IndexVm(TaxAssistantSettings Settings, bool TablesReady, bool PortalKeyAvailable, TaxAssistantFilter Filter, TaxAssistantStats? Stats, string? Error);

    [HttpGet]
    public async Task<IActionResult> Index(DateTime? from, DateTime? to, string? outcome, string? ip, string? device, string? q)
    {
        var todayVn = TaxAssistantClock.ToVn(DateTime.UtcNow).Date;
        var filter = new TaxAssistantFilter((from ?? todayVn.AddDays(-6)).Date, (to ?? todayVn).Date, outcome, ip, device, q);
        if (filter.ToVn < filter.FromVn) filter = filter with { ToVn = filter.FromVn };
        if ((filter.ToVn - filter.FromVn).TotalDays > 366) filter = filter with { FromVn = filter.ToVn.AddDays(-366) };
        try
        {
            var (settings, ready) = await admin.SettingsAsync();
            var stats = ready ? await admin.StatsAsync(filter) : null;
            return View(new IndexVm(settings, ready, aiOptions.HasAnthropic, filter, stats, null));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "WEBSITE_TAXAI_LOAD_FAILED");
            return View(new IndexVm(new TaxAssistantSettings(), false, aiOptions.HasAnthropic, filter, null, "Không đọc được dữ liệu trợ lý AI. Vui lòng thử lại sau."));
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AdminPermissions.Policy.WebsiteSettingsEdit)]
    public async Task<IActionResult> Settings(bool enabled, string? model, int perDevice, int perIp, int total, int maxChars)
    {
        if (UsersController.ActorId(User) is not Guid actor) return Forbid();
        if (TaxAssistantModels.Find(model) is null) { TempData["Error"] = "Chọn model trong danh sách."; return RedirectToAction(nameof(Index)); }
        if (perDevice is < 0 or > 50 || perIp is < 0 or > 500 || total is < 0 or > 100_000 || maxChars is < 200 or > 4000)
        { TempData["Error"] = "Giá trị chưa hợp lệ: số lượt mỗi máy 0–50, mỗi IP 0–500, cả website 0–100.000, độ dài mô tả 200–4.000 ký tự."; return RedirectToAction(nameof(Index)); }
        await admin.SaveSettingsAsync(actor, Ip, new TaxAssistantSettings
        {
            Enabled = enabled, Model = model!, PerDevicePerDay = perDevice, PerIpPerDay = perIp, TotalPerDay = total, MaxChars = maxChars
        });
        TempData["Success"] = "Đã lưu cài đặt trợ lý AI. Website áp dụng ngay ở lượt dùng tiếp theo.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AdminPermissions.Policy.WebsiteSettingsEdit)]
    public async Task<IActionResult> Key(string? apiKey, bool usePortalKey)
    {
        if (UsersController.ActorId(User) is not Guid actor) return Forbid();
        string key, source;
        if (usePortalKey)
        {
            if (!aiOptions.HasAnthropic) { TempData["Error"] = "Portal chưa có khóa Claude trong cấu hình máy chủ."; return RedirectToAction(nameof(Index)); }
            key = aiOptions.AnthropicApiKey!; source = "portal-config";
        }
        else
        {
            key = (apiKey ?? "").Trim();
            if (!key.StartsWith("sk-ant-", StringComparison.Ordinal) || key.Length < 30 || key.Length > 300 || key.Any(char.IsWhiteSpace))
            { TempData["Error"] = "Khóa Claude API phải bắt đầu bằng sk-ant- và không có khoảng trắng."; return RedirectToAction(nameof(Index)); }
            source = "entered";
        }
        await admin.SaveKeyAsync(actor, Ip, key, source);
        TempData["Success"] = "Đã lưu khóa Claude API cho trợ lý AI (được mã hóa trên máy chủ).";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AdminPermissions.Policy.WebsiteSettingsEdit)]
    public async Task<IActionResult> RemoveKey()
    {
        if (UsersController.ActorId(User) is not Guid actor) return Forbid();
        await admin.RemoveKeyAsync(actor, Ip);
        TempData["Success"] = "Đã xóa khóa. Trợ lý AI trên website tạm ẩn cho tới khi có khóa mới.";
        return RedirectToAction(nameof(Index));
    }

    private string? Ip => HttpContext.Connection.RemoteIpAddress?.ToString();
}
