using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using TAWebsite.Core.Data;
using TAWebsite.Core.Tools;
using TAWebsite.Web.Services;

namespace TAWebsite.Web.Controllers;

// Trợ lý AI of /cong-cu/so-sanh-thue (see TAWebsite.Core.Tools.TaxAssistant). Two JSON endpoints, both with the
// antiforgery token in the X-CSRF-TOKEN header:
//   POST /cong-cu/so-sanh-thue/tro-ly/luot  turns left today for this visitor (shown under the box)
//   POST /cong-cu/so-sanh-thue/tro-ly       read the description with Claude, return the form values
// The visitor is identified by an HttpOnly cookie, an id kept in the browser's storage and a browser fingerprint sent by
// the page; the client address only counts for the per-IP limit. One request per device runs at a time.
public sealed partial class TaxAssistantController(IWebsiteReader reader, ITaxAssistantStore store, ITaxAssistantModel model, TimeProvider clock,
    ILogger<TaxAssistantController> logger) : Controller
{
    public const string DeviceCookie = "ta-tool-id";
    private static readonly ConcurrentDictionary<string, byte> Running = new(StringComparer.Ordinal);

    public sealed record VisitorBody(string? LocalId, string? Fp);
    public sealed record AskBody(string? Text, string? Channel, string? LocalId, string? Fp);

    [HttpPost("/cong-cu/so-sanh-thue/tro-ly/luot")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(4_096)]
    public async Task<IActionResult> Turns([FromBody] VisitorBody? body)
    {
        var settings = await SafeSettings();
        if (settings is null || !settings.Enabled || !settings.HasKey) return Json(new { ok = true, enabled = false });
        var visitor = Visitor(body?.LocalId, body?.Fp);
        var counts = await store.CountAsync(visitor, TaxAssistantClock.DayStartUtc(clock.GetUtcNow().UtcDateTime));
        return Json(new { ok = true, enabled = true, remaining = Remaining(settings, counts), perDay = settings.PerDevicePerDay, maxChars = settings.MaxChars });
    }

    [HttpPost("/cong-cu/so-sanh-thue/tro-ly")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(32_768)]
    public async Task<IActionResult> Ask([FromBody] AskBody? body, CancellationToken ct)
    {
        var settings = await SafeSettings();
        if (settings is null || !settings.Enabled || !settings.HasKey)
            return StatusCode(503, new { ok = false, error = "Trợ lý AI đang tạm nghỉ. Bạn vẫn tự nhập số liệu vào công cụ bên dưới được nhé." });
        var text = (body?.Text ?? "").Trim();
        if (text.Length < 10) return BadRequest(new { ok = false, error = "Bạn mô tả thêm một chút: làm ngành gì, doanh thu khoảng bao nhiêu một năm." });
        if (text.Length > settings.MaxChars) return BadRequest(new { ok = false, error = $"Mô tả tối đa {settings.MaxChars} ký tự." });
        var channel = body?.Channel == "voice" ? "voice" : "text";

        var page = await reader.PageAsync("tool-tax-compare");
        var section = page.Section("calc");
        if (!page.IsPublished || section is null) return NotFound();
        var rates = TaxCompare.Rates(section);
        if (rates.Industries.Count == 0) return StatusCode(503, new { ok = false, error = "Công cụ đang được cập nhật." });

        var visitor = Visitor(body?.LocalId, body?.Fp);
        if (!Running.TryAdd(visitor.DeviceId, 0)) return StatusCode(429, new { ok = false, error = "Trợ lý đang xử lý yêu cầu trước của bạn, vui lòng chờ." });
        try
        {
            var counts = await store.CountAsync(visitor, TaxAssistantClock.DayStartUtc(clock.GetUtcNow().UtcDateTime));
            if (Remaining(settings, counts) <= 0)
            {
                await Log(new(visitor, channel, text, TaxAssistantOutcome.Limited, null, null, null, settings.Model, 0, 0, 0, 0, null));
                var why = counts.Total >= settings.TotalPerDay && settings.TotalPerDay > 0
                    ? "Hôm nay trợ lý AI đã hết lượt dùng chung. Bạn vẫn tự nhập số liệu vào công cụ được, hoặc gọi 091 777 1682 để T.A tư vấn."
                    : "Máy của bạn đã dùng hết lượt trợ lý AI hôm nay. Bạn vẫn tự nhập và tính không giới hạn ở công cụ bên dưới, hoặc gọi 091 777 1682.";
                return StatusCode(429, new { ok = false, error = why, remaining = 0 });
            }

            var apiKey = await store.ApiKeyAsync();
            if (string.IsNullOrWhiteSpace(apiKey))
                return StatusCode(503, new { ok = false, error = "Trợ lý AI đang tạm nghỉ. Bạn vẫn tự nhập số liệu vào công cụ bên dưới được nhé." });

            var reply = await model.AskAsync(apiKey, settings.Model, TaxAssistantPrompt.System(rates.Industries), TaxAssistantPrompt.User(text),
                TaxAssistantPrompt.Schema(rates.Industries), ct);
            var cost = TaxAssistantModels.Cost(settings.Model, reply.InputTokens, reply.OutputTokens);
            var answer = reply.Json is null ? null : TaxAssistantPrompt.Parse(reply.Json, rates.Industries);
            if (answer is null)
            {
                await Log(new(visitor, channel, text, TaxAssistantOutcome.Error, null, null, null, settings.Model, reply.InputTokens, reply.OutputTokens, cost,
                    reply.DurationMs, reply.Error ?? "invalid json"));
                return StatusCode(502, new { ok = false, error = "Trợ lý AI chưa đọc được mô tả lúc này. Bạn thử lại sau ít phút, hoặc tự nhập vào công cụ bên dưới." });
            }

            string? summary = null, best = null;
            decimal? revenue = null;
            if (answer.Form is { } form)
            {
                var hkdBook = TaxCompare.Money(section["hkdBookkeepingCost"], 0);
                var dnCost = TaxCompare.Money(section["dnComplianceCost"], 0);
                best = TaxCompare.Compute(form.ToInput(hkdBook, dnCost), rates).Best;
                summary = TaxAssistantPrompt.Summary(form, rates.Industries);
                revenue = form.Revenue;
            }
            await Log(new(visitor, channel, text, answer.OnTopic ? TaxAssistantOutcome.Filled : TaxAssistantOutcome.OffTopic, summary, revenue, best,
                settings.Model, reply.InputTokens, reply.OutputTokens, cost, reply.DurationMs, null,
                answer.Form is null ? null : TaxAssistantLink.FormJson(answer.Form),
                string.Join("\n", new[] { answer.Reply }.Concat(answer.Assumptions.Select(a => "Giả định: " + a)).Concat(answer.Questions.Select(q => "Hỏi thêm: " + q.Question)))));
            var left = Remaining(settings, counts with { Device = counts.Device + 1, Ip = counts.Ip + 1, Total = counts.Total + 1 });
            return Json(new { ok = true, onTopic = answer.OnTopic, reply = answer.Reply, assumptions = answer.Assumptions, form = answer.Form, questions = answer.Questions, remaining = left });
        }
        finally { Running.TryRemove(visitor.DeviceId, out _); }
    }

    /// <summary>Turns left: the smallest of the per-device, per-IP and site-wide limits still open (0 = no limit).</summary>
    public static int Remaining(TaxAssistantSettings s, TaxAssistantCounts c)
    {
        var left = int.MaxValue;
        if (s.PerDevicePerDay > 0) left = Math.Min(left, s.PerDevicePerDay - c.Device);
        if (s.PerIpPerDay > 0) left = Math.Min(left, s.PerIpPerDay - c.Ip);
        if (s.TotalPerDay > 0) left = Math.Min(left, s.TotalPerDay - c.Total);
        return left == int.MaxValue ? 99 : Math.Max(0, left);
    }

    private async Task<TaxAssistantSettings?> SafeSettings()
    {
        try { return await store.SettingsAsync(); }
        catch (Exception ex) { logger.LogWarning(ex, "TAX_ASSISTANT_SETTINGS_UNAVAILABLE"); return null; }
    }

    private async Task Log(TaxAssistantUsage usage)
    {
        try { await store.AddUsageAsync(usage); }
        catch (Exception ex) { logger.LogError(ex, "TAX_ASSISTANT_USAGE_NOT_SAVED outcome {Outcome} in {Input} out {Output}", usage.Outcome, usage.InputTokens, usage.OutputTokens); }
    }

    private TaxAssistantVisitor Visitor(string? localId, string? fp)
    {
        var device = Request.Cookies[DeviceCookie];
        if (device is null || !Hex32().IsMatch(device))
        {
            device = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
            Response.Cookies.Append(DeviceCookie, device, new CookieOptions
            {
                HttpOnly = true, Secure = Request.IsHttps, SameSite = SameSiteMode.Lax, IsEssential = true, MaxAge = TimeSpan.FromDays(400), Path = "/cong-cu"
            });
        }
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var ua = Request.Headers.UserAgent.ToString();
        return new TaxAssistantVisitor(device,
            localId is not null && Hex32().IsMatch(localId) ? localId.ToLowerInvariant() : null,
            fp is not null && Hex64().IsMatch(fp) ? fp.ToLowerInvariant() : null,
            ip is null ? null : TaxAssistantSecret.IpHash(ip),
            ip is null ? null : TaxAssistantSecret.IpPrefix(ip),
            ua.Length == 0 ? null : ua);
    }

    [GeneratedRegex("^[0-9a-fA-F]{32}$")] private static partial Regex Hex32();
    [GeneratedRegex("^[0-9a-fA-F]{64}$")] private static partial Regex Hex64();
}
