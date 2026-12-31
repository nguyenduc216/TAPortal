using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace TAPortal.Integrations.Notifications;

/// <summary>A channel as a settings page shows it: saved values, which secrets are set (never their values), last test.</summary>
/// <see cref="SharedOa"/>: a company's Zalo OA channel that sends through T.A's OA (only its template is set).
public sealed record ChannelView(string Channel, string Label, string Audience, IReadOnlyList<ChannelField> Fields, bool IsEnabled, IReadOnlySet<string> Events,
    IReadOnlyDictionary<string, string> Settings, IReadOnlySet<string> SecretKeys, DateTime? LastTestAtUtc, string? LastTestResult, bool SharedOa = false);

/// <summary>Settings pages of T.A Admin (scope SYSTEM) and of a company (scope CUSTOMER, its own id only).</summary>
public sealed class NotificationSettings(INotificationStore store, ISecretProtector protector, INotificationTransport transport, TimeProvider clock)
{
    // A company may send a few test messages a minute through its own channels; more is refused (no spam relay).
    private static readonly ConcurrentDictionary<string, Queue<DateTime>> Tests = new();
    public const int TestsPerMinute = 5;

    /// <summary>DNS check that a company's SMTP host is public (replaceable in tests, which never use the network).</summary>
    public Func<string, CancellationToken, Task<bool>> PublicHost { get; init; } = PublicHostGuard.IsPublicAsync;

    public async Task<IReadOnlyList<ChannelView>> ChannelsAsync(string scope, Guid? customerId, CancellationToken ct = default)
    {
        Owner(scope, customerId);
        var saved = await store.ChannelsAsync(scope, customerId, ct);
        var sharedOa = scope == NotificationScope.Customer && await Dispatch.SharedSystemZaloAsync(store, customerId, ct) is not null;
        var views = new List<ChannelView>();
        foreach (var channel in NotificationCatalog.Channels(scope))
        {
            var c = saved.FirstOrDefault(s => s.Channel == channel);
            var secretKeys = c is null ? new HashSet<string>()
                : protector.Unprotect((await store.SecretAsync(scope, customerId, channel, ct))?.Secret).Where(p => !string.IsNullOrEmpty(p.Value)).Select(p => p.Key).ToHashSet();
            var shared = sharedOa && channel == NotificationChannelKind.ZaloOa;
            views.Add(new(channel, NotificationCatalog.Label(channel), NotificationCatalog.Audience(scope, channel), NotificationCatalog.Fields(channel, scope, shared), c?.IsEnabled ?? false,
                c?.Events ?? new HashSet<string>(NotificationEvent.For(scope, channel).Select(e => e.Code)), c?.Settings ?? new Dictionary<string, string>(), secretKeys, c?.LastTestAtUtc, c?.LastTestResult, shared));
        }
        return views;
    }

    /// <summary>
    /// Saves one channel. Blank secret fields keep the saved secret; <paramref name="clearSecrets"/> removes the named ones.
    /// Returns the validation errors (nothing saved when there are any).
    /// </summary>
    public async Task<IReadOnlyList<string>> SaveAsync(string scope, Guid? customerId, string channel, bool enabled, IEnumerable<string> events,
        IReadOnlyDictionary<string, string?> form, IEnumerable<string> clearSecrets, Guid actor, CancellationToken ct = default)
    {
        Owner(scope, customerId);
        if (!NotificationCatalog.Allowed(scope, channel)) return ["Kênh không được hỗ trợ."];
        var shared = scope == NotificationScope.Customer && channel == NotificationChannelKind.ZaloOa && await Dispatch.SharedSystemZaloAsync(store, customerId, ct) is not null;
        var fields = NotificationCatalog.Fields(channel, scope, shared);
        var settings = new Dictionary<string, string>();
        var secrets = protector.Unprotect((await store.SecretAsync(scope, customerId, channel, ct))?.Secret);
        foreach (var key in clearSecrets) secrets.Remove(key);
        foreach (var f in fields)
        {
            var value = form.TryGetValue(f.Key, out var v) ? v?.Trim() : null;
            if (value is { Length: > 2000 }) return [$"{f.Label} quá dài."];
            if (f.Secret) { if (!string.IsNullOrEmpty(value)) secrets[f.Key] = value; }
            else if (!string.IsNullOrEmpty(value)) settings[f.Key] = value;
        }
        var errors = NotificationCatalog.Validate(channel, settings, secrets, enabled, scope, shared);
        if (channel == NotificationChannelKind.Smtp && scope == NotificationScope.Customer && settings.TryGetValue("host", out var host) && errors.Count == 0
            && !await PublicHost(host, ct))
            errors.Add("Máy chủ SMTP phải là địa chỉ công khai trên Internet.");
        if (errors.Count > 0) return errors;
        // Only known secret keys are kept.
        var kept = secrets.Where(p => fields.Any(f => f.Secret && f.Key == p.Key)).ToDictionary(p => p.Key, p => p.Value);
        await store.SaveChannelAsync(scope, customerId, channel, enabled, NotificationEvent.Join(events.Where(e => NotificationEvent.For(scope, channel).Any(a => a.Code == e))), settings, kept.Count == 0 ? null : protector.Protect(kept), actor, ct);
        return [];
    }

    /// <summary>Sends a test message now (not through the outbox) and records the result on the channel.</summary>
    public async Task<string> TestAsync(string scope, Guid? customerId, string channel, string? recipient, CancellationToken ct = default)
    {
        Owner(scope, customerId);
        var c = (await store.ChannelsAsync(scope, customerId, ct)).FirstOrDefault(x => x.Channel == channel);
        if (c is null) return "Chưa lưu cấu hình kênh này.";
        if (!TryTest(scope, customerId)) return "Bạn đã gửi thử quá nhiều lần, vui lòng thử lại sau một phút.";
        var now = clock.GetUtcNow().UtcDateTime;
        var to = channel == NotificationChannelKind.TelegramGroup ? c.Settings.GetValueOrDefault("chatId") : recipient?.Trim();
        if (string.IsNullOrEmpty(to)) return channel == NotificationChannelKind.Smtp ? "Vui lòng nhập email nhận thử." : channel == NotificationChannelKind.ZaloOa ? "Vui lòng nhập số điện thoại nhận thử." : "Vui lòng nhập chat ID nhận thử.";
        var sample = new NotifiableTransaction(0, Tingee.PaymentTxStatus.Matched, null, null, 10_000, "DH000000-0000", "0000000000", now, customerId, "Doanh nghiệp mẫu",
            Guid.Empty, "DH000000-0000", 10_000, 10_000, Tingee.TingeeOrderStatus.Paid, "Khách hàng mẫu", null, null);
        var data = c.Settings.TryGetValue("templateData", out var tpl) && NotificationCatalog.TemplateData(tpl) is { } map ? NotificationPlanner.Fill(map, NotificationPlanner.Values(sample)) : null;
        var message = new OutboxMessage($"test:{Guid.NewGuid():N}", scope, customerId, channel, to, scope == NotificationScope.Portal ? "Tin thử từ T.A Portal" : "Tin thử từ hệ thống hóa đơn điện tử",
            "Đây là tin nhắn thử. Kênh thông báo đã được cấu hình đúng.", data, null);
        var (result, _) = await Dispatch.SendAsync(store, protector, transport, c, message, ct);
        var text = result.Ok ? $"Gửi thử thành công tới {to}." : $"Gửi thử thất bại: {result.Error}";
        await store.RecordTestAsync(scope, customerId, channel, text, ct);
        return text;
    }

    /// <summary>
    /// "Kiểm tra mẫu với Zalo" (operator 2026-12-01, step 2): reads the company's ZNS template from Zalo through the OA that
    /// sends it (its own, or T.A's when it shares it) and maps its parameters onto the payment data. Refreshed tokens are
    /// saved like a send; nothing else is written, the company applies the mapping and saves the channel itself.
    /// </summary>
    public async Task<ZaloTemplateCheck> CheckZaloTemplateAsync(Guid customerId, string? templateId, CancellationToken ct = default)
    {
        const string scope = NotificationScope.Customer;
        Owner(scope, customerId);
        var own = (await store.ChannelsAsync(scope, customerId, ct)).FirstOrDefault(x => x.Channel == NotificationChannelKind.ZaloOa);
        var id = (string.IsNullOrWhiteSpace(templateId) ? own?.Settings.GetValueOrDefault("templateId") : templateId)?.Trim() ?? "";
        if (id.Length == 0) return new(id, null, null, "Nhập mã mẫu ZNS trước khi kiểm tra.");
        if (!NotificationCatalog.TemplateId(id)) return new(id, null, null, "Mã mẫu ZNS chỉ gồm chữ và số.");
        var sender = await Dispatch.SharedSystemZaloAsync(store, customerId, ct) ?? own;
        if (sender is null) return new(id, null, null, "Lưu App ID, secret key và refresh token của Zalo OA trước khi kiểm tra mẫu.");
        if (!TryTest(scope, customerId)) return new(id, null, null, "Bạn đã kiểm tra quá nhiều lần, vui lòng thử lại sau một phút.");
        var secret = await store.SecretAsync(sender.Scope, sender.CustomerId, sender.Channel, ct);
        var read = await transport.ReadZaloTemplateAsync(sender, protector.Unprotect(secret?.Secret), id, ct);
        if (read.Secrets is { } fresh && secret is { } s) await store.ReplaceSecretAsync(sender.Scope, sender.CustomerId, sender.Channel, s.Version, protector.Protect(fresh), ct);
        if (read.Info is not { } info) return new(id, null, null, read.Error ?? "Không đọc được mẫu từ Zalo.");
        var current = own?.Settings.GetValueOrDefault("templateData") is string json ? NotificationCatalog.TemplateData(json) : null;
        return new(id, info, ZnsTemplateMatcher.Match(info, current), null);
    }

    /// <summary>
    /// Sends one email now through the SYSTEM SMTP channel (not the outbox); null when sent, else the reason.
    /// Used for account emails of the Admin portal (operator 2026-11-13: the new password after a change).
    /// </summary>
    public async Task<string?> SendSystemEmailAsync(string to, string subject, string body, CancellationToken ct = default)
    {
        // Operator 2026-11-15: the Portal email channel (tab "Portal") first; until it is on, the SYSTEM email channel.
        var c = (await store.ChannelsAsync(NotificationScope.Portal, null, ct)).FirstOrDefault(x => x.Channel == NotificationChannelKind.Smtp && x.IsEnabled)
            ?? (await store.ChannelsAsync(NotificationScope.System, null, ct)).FirstOrDefault(x => x.Channel == NotificationChannelKind.Smtp && x.IsEnabled);
        if (c is null) return "Chưa bật kênh email của Portal hay của Hóa đơn tự động.";
        var message = new OutboxMessage($"account:{Guid.NewGuid():N}", c.Scope, null, NotificationChannelKind.Smtp, to.Trim(), subject, body, null, null);
        var (result, _) = await Dispatch.SendAsync(store, protector, transport, c, message, ct);
        return result.Ok ? null : result.Error ?? "Gửi email thất bại.";
    }

    /// <summary>
    /// Sends one ZNS template message now through the SYSTEM Zalo OA channel (not the outbox), with another template than the
    /// channel's payment one; null when sent, else the reason. Used for the phone OTP (ZALO-MINI-APP, operator 2026-11-13).
    /// </summary>
    public async Task<string?> SendSystemZnsAsync(string phone, string templateId, IReadOnlyDictionary<string, string> data, CancellationToken ct = default)
    {
        var c = (await store.ChannelsAsync(NotificationScope.System, null, ct)).FirstOrDefault(x => x.Channel == NotificationChannelKind.ZaloOa);
        if (c is null || !c.IsEnabled) return "Chưa bật kênh Zalo OA hệ thống.";
        var settings = new Dictionary<string, string>(c.Settings) { ["templateId"] = templateId };
        var message = new OutboxMessage($"otp:{Guid.NewGuid():N}", NotificationScope.System, null, NotificationChannelKind.ZaloOa, phone, null, "", data, null);
        var (result, _) = await Dispatch.SendAsync(store, protector, transport, c with { Settings = settings }, message, ct);
        return result.Ok ? null : result.Error ?? "Gửi tin Zalo thất bại.";
    }

    /// <summary>The companies sharing the system Zalo OA (operator 2026-12-03: their products may be listed in the OA's step 2).</summary>
    public async Task<IReadOnlySet<string>> SharedTaxCodesAsync(CancellationToken ct = default) =>
        (await store.ChannelsAsync(NotificationScope.System, null, ct)).FirstOrDefault(x => x.Channel == NotificationChannelKind.ZaloOa && x.IsEnabled) is { } c
        && NotificationCatalog.TaxCodes(c.Settings.GetValueOrDefault("sharedTaxCodes")) is { } codes ? codes : new HashSet<string>();

    /// <summary>The ID of T.A's Zalo OA set on the SYSTEM channel in Admin (operator 2026-12-01); null when the channel is off or has none.</summary>
    public async Task<string?> SystemOaIdAsync(CancellationToken ct = default) =>
        (await store.ChannelsAsync(NotificationScope.System, null, ct)).FirstOrDefault(x => x.Channel == NotificationChannelKind.ZaloOa && x.IsEnabled) is { } c
        && c.Settings.TryGetValue("oaId", out var id) && System.Text.RegularExpressions.Regex.IsMatch(id ?? "", "^[0-9]{5,30}$") ? id!.Trim() : null;

    /// <summary>
    /// Operator 2026-12-14: the template "Hoàn tất xác nhận pháp lý" on the SYSTEM Zalo OA channel, 683520 when not set;
    /// null when the channel is off.
    /// </summary>
    public async Task<string?> SystemConsentTemplateIdAsync(CancellationToken ct = default) =>
        (await store.ChannelsAsync(NotificationScope.System, null, ct)).FirstOrDefault(x => x.Channel == NotificationChannelKind.ZaloOa && x.IsEnabled) is { } c
            ? (c.Settings.GetValueOrDefault("consentTemplateId")?.Trim() is { Length: > 0 } id ? id : ConsentDoneZns.DefaultTemplateId)
            : null;

    /// <summary>The OTP template set on T.A's SYSTEM Zalo OA channel in Admin (operator 2026-11-17); null when the channel is off or has none.</summary>
    public async Task<string?> SystemOtpTemplateIdAsync(CancellationToken ct = default) =>
        (await store.ChannelsAsync(NotificationScope.System, null, ct)).FirstOrDefault(x => x.Channel == NotificationChannelKind.ZaloOa && x.IsEnabled) is { } c
        && c.Settings.TryGetValue("otpTemplateId", out var id) && !string.IsNullOrWhiteSpace(id) ? id.Trim() : null;

    /// <summary>
    /// Admin "Gửi thử OTP": one OTP message with a random code through the SYSTEM Zalo OA channel and the given template,
    /// under the same per-minute limit as the other tests; the result is recorded on the channel.
    /// </summary>
    public async Task<string> TestOtpAsync(string? recipient, string? templateId, string parameter, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(templateId)) return "Chưa có mã mẫu ZNS OTP.";
        if (NotificationCatalog.ZaloPhone(recipient) is not string phone) return "Vui lòng nhập số điện thoại di động nhận thử (ví dụ 0912345678).";
        if (!TryTest(NotificationScope.System, null)) return "Bạn đã gửi thử quá nhiều lần, vui lòng thử lại sau một phút.";
        var code = System.Security.Cryptography.RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        var error = await SendSystemZnsAsync(phone, templateId.Trim(), new Dictionary<string, string> { [parameter] = code }, ct);
        var text = error is null ? $"Gửi thử OTP thành công tới {recipient!.Trim()} (mã {code})." : $"Gửi thử OTP thất bại: {error}";
        await store.RecordTestAsync(NotificationScope.System, null, NotificationChannelKind.ZaloOa, text, ct);
        return text;
    }

    /// <summary>The temporary-password template set on T.A's SYSTEM Zalo OA channel in Admin (operator 2026-11-30); null when the channel is off or has none.</summary>
    public async Task<string?> SystemPasswordTemplateIdAsync(CancellationToken ct = default) =>
        (await store.ChannelsAsync(NotificationScope.System, null, ct)).FirstOrDefault(x => x.Channel == NotificationChannelKind.ZaloOa && x.IsEnabled) is { } c
        && c.Settings.TryGetValue("passwordTemplateId", out var id) && !string.IsNullOrWhiteSpace(id) ? id.Trim() : null;

    /// <summary>
    /// Sends a temporary password by ZNS (template "Thông tin đăng nhập tài khoản": customer_name, phone, password, issued_time) through
    /// T.A's SYSTEM Zalo OA channel. Null when sent; otherwise the reason (no template, no valid phone, Zalo error). Never throws
    /// for a store or network failure: the account change it follows has already been made.
    /// </summary>
    public async Task<string?> SendTemporaryPasswordAsync(string? phone, string? name, string password, CancellationToken ct = default)
    {
        try
        {
            if (NotificationCatalog.ZaloPhone(phone) is not string to) return "Không có số điện thoại di động hợp lệ.";
            if (await SystemPasswordTemplateIdAsync(ct) is not string templateId) return "Chưa cấu hình mẫu ZNS mật khẩu tạm.";
            return await SendSystemZnsAsync(to, templateId, TemporaryPasswordZns.Data(name, to, password, clock.GetUtcNow().UtcDateTime), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return "Gửi Zalo thất bại: " + ex.GetType().Name;
        }
    }

    /// <summary>Admin "Gửi thử mật khẩu": the temporary-password template with a sample (unusable) password, same limit as the other tests.</summary>
    public async Task<string> TestPasswordAsync(string? recipient, CancellationToken ct = default)
    {
        if (await SystemPasswordTemplateIdAsync(ct) is not string templateId) return "Chưa có mã mẫu ZNS mật khẩu tạm (hoặc kênh Zalo OA hệ thống đang tắt).";
        if (NotificationCatalog.ZaloPhone(recipient) is not string phone) return "Vui lòng nhập số điện thoại di động nhận thử (ví dụ 0912345678).";
        if (!TryTest(NotificationScope.System, null)) return "Bạn đã gửi thử quá nhiều lần, vui lòng thử lại sau một phút.";
        var sample = "Thu" + System.Security.Cryptography.RandomNumberGenerator.GetInt32(0, 100_000).ToString("D5") + "@";
        var error = await SendSystemZnsAsync(phone, templateId, TemporaryPasswordZns.Data("Khách hàng thử", phone, sample, clock.GetUtcNow().UtcDateTime), ct);
        var text = error is null ? $"Gửi thử mật khẩu tạm thành công tới {recipient!.Trim()} (mật khẩu mẫu {sample}, không dùng được)." : $"Gửi thử mật khẩu tạm thất bại: {error}";
        await store.RecordTestAsync(NotificationScope.System, null, NotificationChannelKind.ZaloOa, text, ct);
        return text;
    }

    /// <summary>
    /// Admin "Gửi thử yêu cầu chuyển khoản" (operator 2026-12-05): the transfer-request template for a sample order "TEST" of
    /// 2.000 đ (Zalo's smallest amount), same limit as the other tests. A transfer made from it lands unmatched on the account.
    /// </summary>
    public async Task<string> TestTransferAsync(string? recipient, CancellationToken ct = default)
    {
        var c = (await store.ChannelsAsync(NotificationScope.System, null, ct)).FirstOrDefault(x => x.Channel == NotificationChannelKind.ZaloOa && x.IsEnabled);
        if (c?.Settings.GetValueOrDefault("transferContentTemplateId")?.Trim() is not { Length: > 0 } templateId) return "Chưa có mã mẫu ZNS yêu cầu chuyển khoản (hoặc kênh Zalo OA hệ thống đang tắt).";
        if (NotificationCatalog.ZaloPhone(recipient) is not string phone) return "Vui lòng nhập số điện thoại di động nhận thử (ví dụ 0912345678).";
        if (!TryTest(NotificationScope.System, null)) return "Bạn đã gửi thử quá nhiều lần, vui lòng thử lại sau một phút.";
        var now = clock.GetUtcNow().UtcDateTime;
        var data = TransferRequestZns.Data(new ZaloOaTransferOrder(Guid.Empty, Guid.Empty, "TEST", null, TransferRequestZns.MinAmount, 0, "Khách hàng thử", phone, null, null, now.AddHours(1),
            Description: "Đơn thử gửi mẫu yêu cầu chuyển khoản"), phone, now, content: true);
        var error = await SendSystemZnsAsync(phone, templateId, data, ct);
        var text = error is null ? $"Gửi thử yêu cầu chuyển khoản thành công tới {recipient!.Trim()} (đơn mẫu TEST, 2.000 đ; không chuyển khoản theo tin này)." : $"Gửi thử yêu cầu chuyển khoản thất bại: {error}";
        await store.RecordTestAsync(NotificationScope.System, null, NotificationChannelKind.ZaloOa, text, ct);
        return text;
    }

    /// <summary>
    /// Admin "Gửi thử hóa đơn điện tử" (operator 2026-12-09): the ZNS "Thanh toán thành công và hóa đơn điện tử" for a sample
    /// order TEST (2.000 đ, invoice 00000000), same limit as the other tests. Its button opens a page that does not exist.
    /// </summary>
    public async Task<string> TestInvoiceAsync(string? recipient, CancellationToken ct = default)
    {
        var c = (await store.ChannelsAsync(NotificationScope.System, null, ct)).FirstOrDefault(x => x.Channel == NotificationChannelKind.ZaloOa && x.IsEnabled);
        if (c?.Settings.GetValueOrDefault("invoiceTemplateId")?.Trim() is not { Length: > 0 } templateId) return "Chưa có mã mẫu ZNS thanh toán thành công và hóa đơn điện tử (hoặc kênh Zalo OA hệ thống đang tắt).";
        if (NotificationCatalog.ZaloPhone(recipient) is not string phone) return "Vui lòng nhập số điện thoại di động nhận thử (ví dụ 0912345678).";
        if (!TryTest(NotificationScope.System, null)) return "Bạn đã gửi thử quá nhiều lần, vui lòng thử lại sau một phút.";
        var data = InvoiceIssuedZns.Data(new ZaloOaInvoice(Guid.Empty, Guid.Empty, "TEST", "Hóa đơn tự động", "test", phone, "00000000", "TEST",
            clock.GetUtcNow().UtcDateTime, TransferRequestZns.MinAmount, "Khách hàng thử"));
        var error = await SendSystemZnsAsync(phone, templateId, data, ct);
        var text = error is null ? $"Gửi thử hóa đơn điện tử thành công tới {recipient!.Trim()} (đơn mẫu TEST, 2.000 đ)." : $"Gửi thử hóa đơn điện tử thất bại: {error}";
        await store.RecordTestAsync(NotificationScope.System, null, NotificationChannelKind.ZaloOa, text, ct);
        return text;
    }

    private bool TryTest(string scope, Guid? customerId)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var queue = Tests.GetOrAdd($"{scope}:{customerId}", _ => new Queue<DateTime>());
        lock (queue)
        {
            while (queue.Count > 0 && queue.Peek() < now.AddMinutes(-1)) queue.Dequeue();
            if (queue.Count >= TestsPerMinute) return false;
            queue.Enqueue(now);
            return true;
        }
    }

    public Task<NotificationRecipients> RecipientsAsync(Guid customerId, CancellationToken ct = default) => store.RecipientsAsync(customerId, ct);

    public async Task<IReadOnlyList<string>> SaveRecipientsAsync(Guid customerId, string? email, string? zaloPhone, string? telegramChatId, IEnumerable<string> events, Guid actor, CancellationToken ct = default)
    {
        var errors = new List<string>();
        email = string.IsNullOrWhiteSpace(email) ? null : email.Trim();
        zaloPhone = string.IsNullOrWhiteSpace(zaloPhone) ? null : zaloPhone.Trim();
        telegramChatId = string.IsNullOrWhiteSpace(telegramChatId) ? null : telegramChatId.Trim();
        if (email is not null && !NotificationCatalog.Mail(email)) errors.Add("Email nhận thông báo không hợp lệ.");
        if (zaloPhone is not null && NotificationCatalog.ZaloPhone(zaloPhone) is null) errors.Add("Số điện thoại Zalo không hợp lệ (ví dụ 0912345678).");
        if (telegramChatId is not null && !NotificationCatalog.TelegramChat(telegramChatId)) errors.Add("Chat ID Telegram không hợp lệ.");
        if (errors.Count == 0) await store.SaveRecipientsAsync(customerId, new(email, zaloPhone, telegramChatId, NotificationEvent.Parse(string.Join(",", events))), actor, ct);
        return errors;
    }

    public Task<IReadOnlyList<OutboxEntry>> RecentAsync(string? scope, Guid? customerId, int max = 50, CancellationToken ct = default) => store.RecentAsync(scope, customerId, max, ct);

    private static void Owner(string scope, Guid? customerId)
    {
        if (scope is NotificationScope.System or NotificationScope.Portal ? customerId is not null : scope != NotificationScope.Customer || customerId is null)
            throw new ArgumentException("A channel owner is SYSTEM or PORTAL without a customer, or CUSTOMER with one.");
    }
}

/// <summary>Sends through a channel with its decrypted secrets, saving refreshed tokens (optimistically, by version).</summary>
public static class Dispatch
{
    /// <summary>
    /// T.A's SYSTEM Zalo OA channel when it is on and lists the company's tax code in "Doanh nghiệp dùng chung OA" (operator
    /// 2026-11-30: T.A's own company on Hóa đơn tự động notifies its buyers from T.A's OA); otherwise null.
    /// </summary>
    public static async Task<NotificationChannel?> SharedSystemZaloAsync(INotificationStore store, Guid? customerId, CancellationToken ct)
    {
        if (customerId is not Guid id) return null;
        var system = (await store.ChannelsAsync(NotificationScope.System, null, ct)).FirstOrDefault(c => c.Channel == NotificationChannelKind.ZaloOa && c.IsEnabled);
        if (system is null || NotificationCatalog.TaxCodes(system.Settings.GetValueOrDefault("sharedTaxCodes")) is not { Count: > 0 } codes) return null;
        return await store.CustomerTaxCodeAsync(id, ct) is string tax && codes.Contains(tax) ? system : null;
    }

    public static async Task<(SendResult Result, bool SecretsSaved)> SendAsync(INotificationStore store, ISecretProtector protector, INotificationTransport transport,
        NotificationChannel channel, OutboxMessage message, CancellationToken ct)
    {
        // A company sharing T.A's OA: its own template, T.A's App ID and tokens (one token pair, refreshed and saved on the SYSTEM row only).
        if (channel is { Scope: NotificationScope.Customer, Channel: NotificationChannelKind.ZaloOa } && await SharedSystemZaloAsync(store, channel.CustomerId, ct) is { } system)
        {
            var settings = new Dictionary<string, string>(system.Settings);
            settings.Remove("templateId");
            if (channel.Settings.GetValueOrDefault("templateId") is string templateId) settings["templateId"] = templateId;
            channel = system with { Settings = settings };
        }
        var secret = await store.SecretAsync(channel.Scope, channel.CustomerId, channel.Channel, ct);
        var result = await transport.SendAsync(channel, protector.Unprotect(secret?.Secret), message, ct);
        var saved = result.Secrets is { } fresh && secret is { } s && await store.ReplaceSecretAsync(channel.Scope, channel.CustomerId, channel.Channel, s.Version, protector.Protect(fresh), ct);
        return (result, saved);
    }
}

/// <summary>
/// Runs in the webhook site: plans messages for new transactions (outbox, idempotent by EventKey) and sends due messages,
/// retrying a failed one up to <see cref="MaxAttempts"/> times with a growing delay.
/// </summary>
public sealed class NotificationDispatcher(INotificationStore store, ISecretProtector protector, INotificationTransport transport, TimeProvider clock, ILogger<NotificationDispatcher> logger,
    CustomerPushSender? push = null)
{
    public const int MaxAttempts = 5;
    /// <summary>Transactions older than this are never notified (no flood when a channel is switched on).</summary>
    public static readonly TimeSpan PlanWindow = TimeSpan.FromDays(2);

    public async Task<int> PlanAsync(int max = 50, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var pending = await store.UnnotifiedAsync(now - PlanWindow, max, ct);
        if (pending.Count == 0) return 0;
        var system = await store.ChannelsAsync(NotificationScope.System, null, ct);
        var companies = new Dictionary<Guid, (IReadOnlyList<NotificationChannel>, NotificationRecipients)>();
        var queued = 0;
        foreach (var t in pending)
        {
            IReadOnlyList<NotificationChannel> company = [];
            var recipients = NotificationRecipients.Empty;
            if (t.CustomerId is Guid c)
            {
                if (!companies.TryGetValue(c, out var loaded))
                    companies[c] = loaded = (await store.ChannelsAsync(NotificationScope.Customer, c, ct), await store.RecipientsAsync(c, ct));
                (company, recipients) = loaded;
            }
            var messages = NotificationPlanner.Build(t, system, company, recipients);
            await store.EnqueueAsync(t.Id, messages, ct);
            queued += messages.Count;
            // Web push to the company's devices (operator 2026-11-30): once, when the transaction is planned; never blocks the outbox.
            if (push is not null && t.CustomerId is Guid owner && CustomerPushSender.For(t) is { } note)
            {
                try { await push.SendAsync(owner, note, ct: ct); }
                catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogWarning(ex, "WEBPUSH_PLAN_FAILED tx={Id}", t.Id); }
            }
        }
        return queued;
    }

    /// <summary>Failed invoices older than this are not announced (no flood when the chat is switched on).</summary>
    public static readonly TimeSpan InvoiceWindow = TimeSpan.FromDays(1);

    /// <summary>Tells T.A's Telegram chat about invoices that could not be issued (operator 2026-12-31); once per order and reason.</summary>
    public async Task<int> PlanFailedInvoicesAsync(int max = 100, CancellationToken ct = default)
    {
        var system = await store.ChannelsAsync(NotificationScope.System, null, ct);
        if (!system.Any(c => c.Channel == NotificationChannelKind.TelegramGroup && c.IsEnabled && c.Events.Contains(NotificationEvent.InvoiceFailed))) return 0;
        var queued = 0;
        foreach (var f in await store.FailedInvoicesAsync(clock.GetUtcNow().UtcDateTime - InvoiceWindow, max, ct))
            if (NotificationPlanner.Build(f, system) is { } message && await store.QueueAsync(message, ct)) queued++;
        return queued;
    }

    public async Task<int> SendDueAsync(int max = 20, CancellationToken ct = default)
    {
        var sent = 0;
        var channels = new Dictionary<(string, Guid?), IReadOnlyList<NotificationChannel>>();
        foreach (var p in await store.DueAsync(max, ct))
        {
            var m = p.Message;
            var owner = (m.Scope, m.Scope == NotificationScope.System ? (Guid?)null : m.CustomerId);
            if (!channels.TryGetValue(owner, out var list)) channels[owner] = list = await store.ChannelsAsync(owner.Item1, owner.Item2, ct);
            var channel = list.FirstOrDefault(c => c.Channel == m.Channel);
            if (channel is not { IsEnabled: true }) { await store.MarkFailedAsync(p.Id, "Kênh đã tắt hoặc bị xóa", null, ct); continue; }
            var (result, _) = await Dispatch.SendAsync(store, protector, transport, channel, m, ct);
            if (result.Ok) { await store.MarkSentAsync(p.Id, ct); sent++; continue; }
            var attempt = p.Attempts + 1;
            logger.LogWarning("NOTIFICATION_SEND_FAILED id={Id} channel={Channel} scope={Scope} attempt={Attempt} error={Error}", p.Id, m.Channel, m.Scope, attempt, result.Error);
            await store.MarkFailedAsync(p.Id, result.Error ?? "Lỗi không xác định", attempt >= MaxAttempts ? null : clock.GetUtcNow().UtcDateTime.AddMinutes(Math.Pow(2, attempt)), ct);
            if (result.Secrets is not null) channels.Remove(owner);   // tokens changed: reload before the next message
        }
        return sent;
    }
}

public sealed class NotificationWorker(IServiceScopeFactory scopes, ILogger<NotificationWorker> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("NOTIFICATION_WORKER_STARTED interval={Interval}", Interval);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var dispatcher = scope.ServiceProvider.GetRequiredService<NotificationDispatcher>();
                await dispatcher.PlanAsync(ct: stoppingToken);
                // On its own: a problem here must not hold back the payment messages.
                try { await dispatcher.PlanFailedInvoicesAsync(ct: stoppingToken); }
                catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogError(ex, "NOTIFICATION_FAILED_INVOICES_ERROR"); }
                await dispatcher.SendDueAsync(ct: stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "NOTIFICATION_WORKER_ERROR"); }
            try { await Task.Delay(Interval, stoppingToken); } catch (OperationCanceledException) { break; }
        }
    }
}

public static class NotificationServiceCollectionExtensions
{
    /// <summary>Settings, store and transport for a site; <paramref name="worker"/> also plans and sends (the webhook site only).</summary>
    public static IServiceCollection AddNotifications(this IServiceCollection services, bool worker = false)
    {
        services.AddHttpClient(NotificationTransport.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(20)).RemoveAllLoggers();   // URLs carry the Telegram bot token
        services.TryAddSingleton(TimeProvider.System);
        if (OperatingSystem.IsWindows()) services.AddSingleton<ISecretProtector, DpapiSecretProtector>();
        services.AddScoped<INotificationStore, SqlNotificationStore>();
        services.AddScoped<INotificationTransport, NotificationTransport>();
        services.AddScoped<NotificationSettings>();
        // Zalo OA chat links (migration 083): the sites read whether a phone follows T.A's OA; the webhook site also writes them.
        services.TryAddScoped<IZaloOaChatStore, SqlZaloOaChatStore>();
        services.TryAddScoped<ZaloOaChat>();   // "Gửi QR qua Zalo" on an order (operator 2026-12-02)
        services.AddHttpClient(CustomerPushSender.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(15)).RemoveAllLoggers();   // endpoints carry device tokens
        services.AddScoped<ICustomerPushStore, SqlCustomerPushStore>();
        services.AddScoped<CustomerPushSender>();
        if (worker)
        {
            services.AddScoped<NotificationDispatcher>();
            services.AddHostedService<NotificationWorker>();
        }
        return services;
    }
}

/// <summary>
/// Parameters of T.A's approved ZNS template "Thông tin đăng nhập tài khoản" (operator 2026-11-30): customer_name (max 30),
/// password (max 30), issued_time ("HH:mm:ss dd/MM/yyyy", Vietnam time). Operator 2026-12-01: Zalo rejected 674673 ([CT_13]: the
/// customer must be identified by name AND phone), so the resubmitted template also has phone (type "Số điện thoại" (15)), sent in
/// the local form 0912345678.
/// </summary>
public static class TemporaryPasswordZns
{
    public static Dictionary<string, string> Data(string? name, string phone, string password, DateTime nowUtc)
    {
        var who = ZnsName.Short(name);
        return new()
        {
            ["customer_name"] = who,
            ["phone"] = LocalPhone(phone),
            ["password"] = password,
            ["issued_time"] = nowUtc.AddHours(7).ToString("HH:mm:ss dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture)
        };
    }

    /// <summary>84912345678 (the ZNS recipient form) shown as 0912345678.</summary>
    public static string LocalPhone(string phone) => phone.StartsWith("84", StringComparison.Ordinal) ? "0" + phone[2..] : phone;
}
