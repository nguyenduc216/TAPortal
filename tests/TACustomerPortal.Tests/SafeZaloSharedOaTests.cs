using TAPortal.Integrations.Notifications;
using static TACustomerPortal.Tests.SafeNotificationTests;

namespace TACustomerPortal.Tests;

// Operator 2026-11-30: T.A's own company on Hóa đơn tự động notifies its buyers from T.A's Zalo OA. Admin lists the tax codes
// allowed to share the SYSTEM Zalo OA; such a company only sets its template, and every send uses T.A's App ID and one token
// pair (Zalo refresh tokens are single use, so the keys are never copied into a company channel). No SQL, no Zalo.
public sealed class SafeZaloSharedOaTests
{
    private static readonly Guid Ta = Guid.Parse("a0000000-0000-0000-0000-000000000001");
    private static readonly Guid Other = Guid.Parse("b0000000-0000-0000-0000-000000000002");
    private static readonly Guid Actor = Guid.Parse("c0000000-0000-0000-0000-00000000000e");

    private sealed class RecordingTransport : INotificationTransport
    {
        public List<(NotificationChannel Channel, IReadOnlyDictionary<string, string> Secrets, OutboxMessage Message)> Sent { get; } = [];
        public Dictionary<string, string>? Refresh { get; set; }
        public Task<SendResult> SendAsync(NotificationChannel channel, IReadOnlyDictionary<string, string> secrets, OutboxMessage message, CancellationToken ct)
        {
            Sent.Add((channel, secrets, message));
            return Task.FromResult(new SendResult(true, null, Refresh));
        }
    }

    private static async Task<(MemoryNotificationStore, RecordingTransport, NotificationSettings)> Setup(string shared)
    {
        var store = new MemoryNotificationStore();
        store.TaxCodes[Ta] = "0101234567";
        store.TaxCodes[Other] = "0309999999";
        var transport = new RecordingTransport();
        var settings = new NotificationSettings(store, new PlainProtector(), transport, TimeProvider.System);
        Assert.Empty(await settings.SaveAsync(NotificationScope.System, null, NotificationChannelKind.ZaloOa, true, [], new Dictionary<string, string?>
        {
            ["appId"] = "1234567890", ["appSecret"] = "ta-secret", ["refreshToken"] = "ta-refresh", ["otpTemplateId"] = "674675", ["sharedTaxCodes"] = shared
        }, [], Actor));
        return (store, transport, settings);
    }

    private static readonly Dictionary<string, string?> Template = new() { ["templateId"] = "700001", ["templateData"] = """{"order_code":"{order_no}"}""" };

    [Fact]
    public void AdminListsTheCompaniesByTaxCode()
    {
        var field = Assert.Single(NotificationCatalog.Fields(NotificationChannelKind.ZaloOa, NotificationScope.System), f => f.Key == "sharedTaxCodes");
        Assert.False(field.Secret || field.Required);
        Assert.DoesNotContain(NotificationCatalog.Fields(NotificationChannelKind.ZaloOa, NotificationScope.Customer), f => f.Key == "sharedTaxCodes");

        Assert.Equal(["0101234567", "0312345678-001"], NotificationCatalog.TaxCodes(" 0101234567,0312345678-001\n0101234567 ")!.Order());
        Assert.Empty(NotificationCatalog.TaxCodes("")!);
        Assert.Null(NotificationCatalog.TaxCodes("0101234567, MST123"));
        var secrets = new Dictionary<string, string> { ["appSecret"] = "s", ["refreshToken"] = "r" };
        Assert.Contains(NotificationCatalog.Validate(NotificationChannelKind.ZaloOa, new Dictionary<string, string> { ["appId"] = "1234567890", ["otpTemplateId"] = "1", ["sharedTaxCodes"] = "12345" },
            secrets, true, NotificationScope.System), e => e.StartsWith("Mã số thuế dùng chung OA", StringComparison.Ordinal));

        // A sharing company sets only its template: no OA keys are asked for.
        Assert.Equal(["templateId", "templateData"], NotificationCatalog.Fields(NotificationChannelKind.ZaloOa, NotificationScope.Customer, sharedOa: true).Select(f => f.Key));
        Assert.Empty(NotificationCatalog.Validate(NotificationChannelKind.ZaloOa, new Dictionary<string, string> { ["templateId"] = "1", ["templateData"] = """{"a":"b"}""" },
            new Dictionary<string, string>(), true, NotificationScope.Customer, sharedOa: true));
    }

    [Fact]
    public async Task OnlyAListedCompanySendsThroughTheOaOfTA()
    {
        var (_, _, settings) = await Setup("0101234567");

        Assert.Empty(await settings.SaveAsync(NotificationScope.Customer, Ta, NotificationChannelKind.ZaloOa, true, [], Template, [], Actor));
        var view = Assert.Single(await settings.ChannelsAsync(NotificationScope.Customer, Ta), c => c.Channel == NotificationChannelKind.ZaloOa);
        Assert.True(view.SharedOa);
        Assert.DoesNotContain(view.Fields, f => f.Secret || f.Key == "appId");
        Assert.False((await settings.ChannelsAsync(NotificationScope.Customer, Ta)).Single(c => c.Channel == NotificationChannelKind.Smtp).SharedOa);

        // Another company still needs its own OA.
        Assert.NotEmpty(await settings.SaveAsync(NotificationScope.Customer, Other, NotificationChannelKind.ZaloOa, true, [], Template, [], Actor));
        Assert.False((await settings.ChannelsAsync(NotificationScope.Customer, Other)).Single(c => c.Channel == NotificationChannelKind.ZaloOa).SharedOa);
    }

    [Fact]
    public async Task ASharedSendUsesTheKeysOfTAAndTheTemplateOfTheCompany()
    {
        var (store, transport, settings) = await Setup("0312345678-001, 0101234567");
        Assert.Empty(await settings.SaveAsync(NotificationScope.Customer, Ta, NotificationChannelKind.ZaloOa, true, [], Template, [], Actor));
        transport.Refresh = new() { ["appSecret"] = "ta-secret", ["refreshToken"] = "ta-refresh-2", ["accessToken"] = "access-2" };
        var systemVersion = store.Rows[(NotificationScope.System, null, NotificationChannelKind.ZaloOa)].Version;

        Assert.StartsWith("Gửi thử thành công", await settings.TestAsync(NotificationScope.Customer, Ta, NotificationChannelKind.ZaloOa, "0912345678"));
        var (channel, secrets, message) = Assert.Single(transport.Sent);
        Assert.Equal(NotificationScope.System, channel.Scope);
        Assert.Equal("1234567890", channel.Settings["appId"]);
        Assert.Equal("700001", channel.Settings["templateId"]);          // the company's template, not an OA one
        Assert.Equal("ta-refresh", secrets["refreshToken"]);
        Assert.Equal((NotificationScope.Customer, (Guid?)Ta), (message.Scope, message.CustomerId));
        Assert.Equal("DH000000-0000", message.TemplateData!["order_code"]);

        // The refreshed token pair is saved on T.A's channel only; the company channel never holds OA keys.
        var system = store.Rows[(NotificationScope.System, null, NotificationChannelKind.ZaloOa)];
        Assert.Equal(systemVersion + 1, system.Version);
        Assert.Equal("ta-refresh-2", new PlainProtector().Unprotect(system.Secret)["refreshToken"]);
        Assert.Null(store.Rows[(NotificationScope.Customer, Ta, NotificationChannelKind.ZaloOa)].Secret);
    }

    [Fact]
    public async Task RemovingTheCompanyOrSwitchingTheOaOffStopsSharing()
    {
        var (_, _, settings) = await Setup("0101234567");
        Assert.True((await settings.ChannelsAsync(NotificationScope.Customer, Ta)).Single(c => c.Channel == NotificationChannelKind.ZaloOa).SharedOa);

        var (_, _, removed) = await Setup("");
        Assert.False((await removed.ChannelsAsync(NotificationScope.Customer, Ta)).Single(c => c.Channel == NotificationChannelKind.ZaloOa).SharedOa);

        var (store, _, off) = await Setup("0101234567");
        Assert.Empty(await off.SaveAsync(NotificationScope.System, null, NotificationChannelKind.ZaloOa, false, [], new Dictionary<string, string?> { ["appId"] = "1234567890", ["sharedTaxCodes"] = "0101234567" }, [], Actor));
        Assert.Null(await Dispatch.SharedSystemZaloAsync(store, Ta, CancellationToken.None));
    }

    [Fact]
    public void TheCustomerPageExplainsTheSharedOaWithoutNamingTA()
    {
        var view = File.ReadAllText(Path.Combine(Root(), "src", "TACustomerPortal.Web", "Views", "Notifications", "Index.cshtml"));
        var note = view[view.IndexOf("data-cp-zalo-shared", StringComparison.Ordinal)..];
        note = note[..note.IndexOf("</div></div>", StringComparison.Ordinal)];
        Assert.Contains("Zalo OA của Hóa đơn tự động", note);
        Assert.DoesNotContain("T.A", note);
    }

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "TAPortal.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
